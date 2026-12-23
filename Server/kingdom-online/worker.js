import { DurableObject } from "cloudflare:workers";

/**
 * Комнаты для игры с друзьями. Сервер ничего не знает о правилах игры: он только передаёт сообщения между телефонами.
 * Мир живёт на телефоне того, кто создал комнату (хозяин), гости подключаются по её ID.
 *
 * GET  /rooms/new?role=host        → WebSocket хозяина новой комнаты: в hello приходят id и key. ID отдают другу, key остаётся у хозяина,
 *                                    с ним он возвращается после обрыва
 * GET  /rooms/{id}?role=host&key=… → WebSocket хозяина
 * GET  /rooms/{id}?role=guest&name=… → WebSocket гостя
 *
 * Двоичные сообщения — игра. Хозяин ставит первым байтом, кому: 0 — всем, иначе номер гостя. Гостевое сообщение приходит
 * хозяину с номером гостя в первом байте. Текстовые сообщения — служебные: hello, peer, left, host.
 */
const PROTOCOL = 1;
const MAX_GUESTS = 3;
// Only small numerical game messages and compressed voice are relayed. The one large
// exception is a full world state on join/reconnect; it is never a model or texture.
const KiB = 1024;
const HOST_LIMITS = new Map([[2,64*KiB],[3,KiB],[4,900*KiB],[5,128*KiB],[6,64*KiB],[10,KiB]]);
const GUEST_LIMITS = new Map([[1,512],[7,256],[8,64*KiB],[9,64*KiB],[10,KiB]]);
const RATE = { host: { bytes:256*KiB, burst:1024*KiB, perSecond:140 }, guest: { bytes:64*KiB, burst:128*KiB, perSecond:90 } };
export function permitMessage(fromHost, payload, budget, now) {
  const bytes = new Uint8Array(payload.buffer || payload, payload.byteOffset || 0, payload.byteLength);
  const kind = bytes[fromHost ? 1 : 0];
  const limit = (fromHost ? HOST_LIMITS : GUEST_LIMITS).get(kind);
  if (!limit || bytes.length < (fromHost ? 2 : 1) || (fromHost && bytes[0] > MAX_GUESTS)) return { code:4002 };
  if (bytes.length > limit) return { code:4008 };
  const cfg = fromHost ? RATE.host : RATE.guest;
  const elapsed = Math.max(0, (now - (budget?.at ?? now)) / 1000);
  const credit = Math.min(cfg.burst, (budget?.credit ?? cfg.burst) + elapsed * cfg.bytes);
  const packets = Math.min(cfg.perSecond * 1.5, (budget?.packets ?? cfg.perSecond * 1.5) + elapsed * cfg.perSecond);
  if (credit < bytes.length || packets < 1) return { code:4008 };
  return { code:0, budget:{ at:now, credit:credit-bytes.length, packets:packets-1 } };
}
/** Пустой мир помнится месяц: друг может зайти по прежнему ID. */
const EMPTY_LIFETIME = 30 * 24 * 60 * 60 * 1000;

const json = (body, status = 200) => new Response(JSON.stringify(body), { status, headers: { "content-type": "application/json", "cache-control": "no-store" } });

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.pathname === "/") return json({ game: "kingdom-online", protocol: PROTOCOL, relay: "bounded-binary-v2" });
    if (url.pathname === "/rooms/new") {
      if (request.headers.get("Upgrade") !== "websocket") return json({ error: "websocket expected" }, 426);
      if (url.searchParams.get("role") !== "host" || Number(url.searchParams.get("v")) !== PROTOCOL) return json({ error: "invalid host/version" }, 400);
      for (let i = 0; i < 6; i++) {
        const id = String(10000000 + (crypto.getRandomValues(new Uint32Array(1))[0] % 90000000)), room = env.ROOM.get(env.ROOM.idFromName(id));
        const key = await room.open();
        if (!key) continue;
        url.pathname = "/rooms/" + id;
        url.searchParams.set("key", key);
        url.searchParams.set("id", id);
        return room.fetch(new Request(url, request));
      }
      return json({ error: "busy" }, 503);
    }
    if (url.pathname === "/selftest") return json(await selftest(env));
    const m = url.pathname.match(/^\/rooms\/(\d{8})$/);
    if (!m) return json({ error: "not found" }, 404);
    if (request.headers.get("Upgrade") !== "websocket") return json({ error: "websocket expected" }, 426);
    return env.ROOM.get(env.ROOM.idFromName(m[1])).fetch(request);
  }
};

export class Room extends DurableObject {
  constructor(ctx, env) {
    super(ctx, env);
    // Живая ли связь, проверяется без пробуждения комнаты.
    ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
    this.rate = new Map();
  }

  /** Занимает комнату. null — такая уже есть. */
  async open() {
    if (await this.ctx.storage.get("key")) return null;
    const key = [...crypto.getRandomValues(new Uint8Array(16))].map(b => b.toString(16).padStart(2, "0")).join("");
    await this.ctx.storage.put("key", key);
    await this.ctx.storage.setAlarm(Date.now() + EMPTY_LIFETIME);
    return key;
  }

  async fetch(request) {
    const q = new URL(request.url).searchParams;
    const pair = new WebSocketPair();
    const [client, server] = Object.values(pair);
    const refuse = (code, why) => { server.accept(); server.close(code, why); return new Response(null, { status: 101, webSocket: client }); };
    const key = await this.ctx.storage.get("key");
    if (!key) return refuse(4004, "no room");
    if (Number(q.get("v")) !== PROTOCOL) return refuse(4001, "version");
    if (q.get("role") !== "host" && q.get("role") !== "guest") return refuse(4002, "role");
    const name = (q.get("name") || "").slice(0, 24);
    if (q.get("role") === "host") {
      if (q.get("key") !== key) return refuse(4003, "key");
      // Хозяин вернулся после обрыва: прежнее соединение уже мертво.
      for (const old of this.ctx.getWebSockets("host")) old.close(4000, "replaced");
      this.ctx.acceptWebSocket(server, ["host"]);
      server.serializeAttachment({ host: true, name });
      server.send(JSON.stringify(q.get("id") ? { t: "hello", n: 0, host: true, id: q.get("id"), key } : { t: "hello", n: 0, host: true }));
      for (const g of this.guests()) { const a = g.deserializeAttachment(); server.send(JSON.stringify({ t: "peer", n: a.n, name: a.name })); g.send(JSON.stringify({ t: "host", on: true })); }
    } else {
      const guests = this.guests(), taken = new Set(guests.map(g => g.deserializeAttachment().n));
      let n = 1;
      while (taken.has(n)) n++;
      if (n > MAX_GUESTS) return refuse(4005, "full");
      this.ctx.acceptWebSocket(server, ["guest"]);
      server.serializeAttachment({ n, name });
      const host = this.host();
      server.send(JSON.stringify({ t: "hello", n, host: !!host }));
      host?.send(JSON.stringify({ t: "peer", n, name }));
    }
    await this.ctx.storage.deleteAlarm();
    return new Response(null, { status: 101, webSocket: client });
  }

  alive(tag) { return this.ctx.getWebSockets(tag).filter(s => s.readyState === WebSocket.OPEN); }
  host() { return this.alive("host")[0]; }
  guests() { return this.alive("guest"); }

  webSocketMessage(ws, data) {
    if (typeof data === "string") return;
    const from = ws.deserializeAttachment();
    if (!from) return ws.close(4002, "no session");
    const result = permitMessage(!!from.host, data, this.rate.get(ws), Date.now());
    if (result.code) return ws.close(result.code, result.code === 4008 ? "rate or size" : "invalid message");
    this.rate.set(ws, result.budget);
    const bytes = new Uint8Array(data.buffer || data, data.byteOffset || 0, data.byteLength);
    if (from.host) {
      const to = bytes[0], body = bytes.subarray(1);
      for (const g of this.guests()) if (to === 0 || g.deserializeAttachment().n === to) try { g.send(body); } catch { }
      return;
    }
    const body = new Uint8Array(bytes.length + 1);
    body[0] = from.n;
    body.set(bytes, 1);
    try { this.host()?.send(body); } catch { }
  }

  async webSocketClose(ws, code) {
    this.rate.delete(ws);
    try { ws.close(code === 1005 || code === 1006 ? 1000 : code); } catch { }
    const who = ws.deserializeAttachment() || {};
    if (who.host) { if (!this.host()) for (const g of this.guests()) g.send(JSON.stringify({ t: "host", on: false })); }
    else this.host()?.send(JSON.stringify({ t: "left", n: who.n }));
    if (!this.host() && this.guests().length === 0) await this.ctx.storage.setAlarm(Date.now() + EMPTY_LIFETIME);
  }
  webSocketError(ws) { return this.webSocketClose(ws, 1011); }

  /** Пустая комната через месяц забывается, её ID освобождается. */
  async alarm() {
    if (this.host() || this.guests().length > 0) return;
    await this.ctx.storage.deleteAll();
  }
}

/** Проверка на самом сервере: хозяин и гость встречаются в комнате и обмениваются сообщениями. */
async function selftest(env) {
  const id = "0000" + String(1000 + (crypto.getRandomValues(new Uint32Array(1))[0] % 9000));
  const room = env.ROOM.get(env.ROOM.idFromName(id));
  const key = await room.open();
  const join = async query => {
    const ws = (await room.fetch("https://room/?" + query, { headers: { Upgrade: "websocket" } })).webSocket;
    const got = [];
    let wake = () => { };
    ws.accept();
    ws.addEventListener("message", async e => {
      const bytes = typeof e.data === "string" ? null : e.data instanceof Blob ? await e.data.arrayBuffer() : e.data;
      got.push(bytes ? [...new Uint8Array(bytes)].join(",") : e.data);
      wake();
    });
    const next = async () => { for (let i = 0; i < 50 && got.length === 0; i++) await new Promise(r => { wake = r; setTimeout(r, 100); }); return got.shift(); };
    return { ws, next };
  };
  const started = Date.now();
  const host = await join(`role=host&key=${key}&v=1`), hello = await host.next();
  const guest = await join("role=guest&name=друг&v=1"), welcome = await guest.next(), peer = await host.next();
  guest.ws.send(new Uint8Array([7, 8]));
  const up = await host.next();
  host.ws.send(new Uint8Array([0, 5, 6]));
  const down = await guest.next();
  guest.ws.close(1000);
  const left = await host.next();
  host.ws.close(1000);
  return { ok: up === "1,7,8" && down === "5,6", hello, welcome, peer, up, down, left, ms: Date.now() - started };
}
