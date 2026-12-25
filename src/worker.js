import { checkInitData, checkWebhook, onUpdate, setup } from './telegram.js';

export { Player } from './player.js';
export { Hub } from './hub.js';

const GAMES = new Set(['upgrade', 'rocket', 'mines', 'trail', 'plinko', 'storm', 'cases']);
const json = (data, status = 200) => Response.json(data, { status, headers: { 'cache-control': 'no-store' } });
const hubOf = (env) => env.HUB.get(env.HUB.idFromName('main'));
const playerOf = (env, id) => env.PLAYER.get(env.PLAYER.idFromName(id));
const refId = (s) => { const m = /^ref_([a-z0-9]{1,12})$/.exec(s ?? ''); const n = m && parseInt(m[1], 36); return Number.isSafeInteger(n) ? `tg:${n}` : null; };

// Игрок из Telegram (подписанные данные) или гость (случайный ключ, который хранит его браузер).
function auth(request, env) {
  const [kind, value] = (request.headers.get('authorization') ?? '').split(/ (.*)/s);
  if (kind === 'tma' && env.BOT_TOKEN) {
    const u = checkInitData(value ?? '', env.BOT_TOKEN);
    const name = u && (u.first_name || u.username || 'Игрок').slice(0, 24);
    return u && { id: `tg:${u.id}`, name, guest: false, ref: refId(u.start) ?? refId(request.headers.get('x-ref')), code: `ref_${u.id.toString(36)}` };
  }
  if (kind === 'guest' && env.ALLOW_GUESTS === '1' && /^[0-9a-f]{32}$/.test(value ?? '')) return { id: `g:${value}`, name: 'Гость', guest: true, ref: null, code: null };
  return null;
}

async function api(request, env, ctx, path) {
  const user = auth(request, env);
  if (!user) return json({ ok: false, error: 'Откройте игру через бота в Telegram' }, 401);
  const hub = hubOf(env);

  if (path === '/api/live') {
    const game = new URL(request.url).searchParams.get('g');
    return json(await hub.live(user.id, GAMES.has(game) ? game : null));
  }
  if (request.method !== 'POST') return json({ ok: false, error: 'Нужен POST' }, 405);

  const player = playerOf(env, user.id);
  const reply = async ({ events, ...res }) => {
    if (events?.length) ctx.waitUntil(spread(env, hub, user, events));
    return json({ ...res, me: { name: user.name, guest: user.guest, code: user.code } });
  };
  if (path === '/api/watch') return reply(await player.watch(user));
  if (path !== '/api/call') return json({ ok: false, error: 'Нет такого адреса' }, 404);

  const text = await request.text();
  if (text.length > 10_000) return json({ ok: false, error: 'Слишком большой запрос' }, 413);
  let body;
  try { body = JSON.parse(text); } catch { return json({ ok: false, error: 'Неверный запрос' }, 400); }
  const args = body?.args && typeof body.args === 'object' ? body.args : {};

  if (body?.name === 'promo') {
    if (user.guest) return json({ ok: false, error: 'Промокоды работают только в Telegram' });
    const r = await hub.promoUse(String(args.code ?? '').trim().toUpperCase(), user.id);
    if (r.error) return json({ ok: false, error: r.error });
    return reply({ ok: true, result: { sum: r.coins * 100 }, ...(await player.credit(user, r.coins)) });
  }
  return reply(await player.call(user, String(body?.name), args));
}

async function spread(env, hub, user, events) {
  await hub.push(user, events);
  for (const e of events) if (e.kind === 'ref') await playerOf(env, e.to).credit({ id: e.to }, 500, 'ref');
}

export default {
  async fetch(request, env, ctx) {
    const url = new URL(request.url);
    const origin = env.PUBLIC_URL || url.origin;
    if (url.pathname.startsWith('/api/')) return api(request, env, ctx, url.pathname);

    if (url.pathname === '/tg' && request.method === 'POST') {
      if (!env.BOT_TOKEN || !checkWebhook(request, env.BOT_TOKEN)) return new Response('forbidden', { status: 403 });
      const answer = await onUpdate(await request.json(), env, origin, hubOf(env));
      return answer ? json(answer) : new Response('ok');
    }
    if (url.pathname === '/setup') {
      if (!env.BOT_TOKEN) return new Response('Сначала добавьте секрет BOT_TOKEN.', { status: 400 });
      try { return new Response(`Готово: бот @${await setup(env, origin, hubOf(env))} подключён к ${origin}`); }
      catch (e) { return new Response(`Telegram ответил ошибкой: ${e.message}`, { status: 502 }); }
    }
    return env.ASSETS.fetch(request);
  },
};
