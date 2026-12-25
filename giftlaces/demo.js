// Демо без сервера: тот же серверный код (src/player.js, src/hub.js) работает в браузере
// поверх SQLite (sql.js), а запросы /api/* перехватываются. Данные лежат в localStorage.
import { Player } from './src/player.js';
import { Hub } from './src/hub.js';

const SQL = await globalThis.initSqlJs({ locateFile: (f) => `demo/${f}` });
const read = (k) => { try { const s = localStorage.getItem(k); return s && Uint8Array.from(atob(s), (c) => c.charCodeAt(0)); } catch { return null; } };

function storage(key) {
  let db;
  try { db = new SQL.Database(read(key)); db.exec('SELECT 1 FROM sqlite_master'); } catch { db = new SQL.Database(); }
  const exec = (query, ...binds) => {
    let rows = [];
    if (binds.length || /^\s*(SELECT|DELETE|INSERT|UPDATE)/i.test(query)) {
      const st = db.prepare(query);
      try { st.bind(binds); while (st.step()) rows.push(st.getAsObject()); } finally { st.free(); }
    } else db.exec(query);
    return { toArray: () => rows, one: () => { if (rows.length !== 1) throw new Error('ожидалась одна строка'); return rows[0]; } };
  };
  const transactionSync = (fn) => {
    db.run('BEGIN');
    try { const r = fn(); db.run('COMMIT'); return r; } catch (e) { db.run('ROLLBACK'); throw e; }
  };
  const save = () => { let s = ''; for (const b of db.export()) s += String.fromCharCode(b); try { localStorage.setItem(key, btoa(s)); } catch { /* место закончилось или приватный режим */ } };
  return { ctx: { storage: { sql: { exec }, transactionSync } }, save };
}

const mine = storage('gl_demo_player'), common = storage('gl_demo_hub');
const player = new Player(mine.ctx, {}), hub = new Hub(common.ctx, {});
const user = { id: 'g:demo', name: 'Вы', guest: true, ref: null };

async function api(path, body) {
  if (path.startsWith('/api/live')) return hub.live(user.id, new URLSearchParams(path.split('?')[1]).get('g'));
  if (body?.name === 'promo') return { ok: false, error: 'Промокоды работают только в Telegram' };
  const { events, ...res } = path === '/api/watch' ? await player.watch(user) : await player.call(user, String(body?.name), body?.args ?? {});
  if (events?.length) { hub.push(user, events); common.save(); }
  mine.save();
  return { ...res, me: { name: user.name, guest: true, code: null } };
}
const network = globalThis.fetch.bind(globalThis);
globalThis.fetch = async (url, opt) => (typeof url === 'string' && url.startsWith('/api/') ? Response.json(await api(url, opt?.body && JSON.parse(opt.body))) : network(url, opt));
await import('./app.js');
