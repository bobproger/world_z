// Поднимает настоящий сервер через wrangler dev и играет в него по HTTP.
import test, { after, before } from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createHmac, randomBytes } from 'node:crypto';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { play, seedHash, stormCost } from '../public/engine.js';
import { GIFT } from '../public/catalog.js';
import { webhookSecret } from '../src/telegram.js';

const TOKEN = '100:TEST-TOKEN', PORT = 8900 + (process.pid % 90), BASE = `http://127.0.0.1:${PORT}`;
const dir = mkdtempSync(join(tmpdir(), 'giftlaces-'));
let server;

before(async () => {
  let log = '';
  server = spawn('node_modules/.bin/wrangler', ['dev', '--port', PORT, '--inspector-port', PORT + 1000, '--persist-to', dir, '--var', `BOT_TOKEN:${TOKEN}`, '--var', 'ADMIN_ID:7'], { detached: true });
  for (const s of [server.stdout, server.stderr]) s.on('data', (d) => { log += d; });
  for (let i = 0; i < 100; i++) {
    try { if ((await fetch(`${BASE}/engine.js`)).ok) return; } catch { /* ещё не поднялся */ }
    await new Promise((r) => setTimeout(r, 250));
  }
  throw new Error(`сервер не запустился:\n${log}`);
});
after(() => { try { process.kill(-server.pid); } catch { /* уже остановлен */ } rmSync(dir, { recursive: true, force: true }); });

const guest = () => `guest ${randomBytes(16).toString('hex')}`;
function tma(id, extra = {}, token = TOKEN) {
  const q = { auth_date: String(Math.floor(Date.now() / 1000)), query_id: 'x', user: JSON.stringify({ id, first_name: `Игрок${id}` }), ...extra };
  const text = Object.entries(q).map(([k, v]) => `${k}=${v}`).sort().join('\n');
  const key = createHmac('sha256', 'WebAppData').update(token).digest();
  return `tma ${new URLSearchParams({ ...q, hash: createHmac('sha256', key).update(text).digest('hex') })}`;
}
const post = async (who, path, body, headers = {}) => {
  const r = await fetch(BASE + path, { method: 'POST', headers: { authorization: who, ...headers }, body: JSON.stringify(body) });
  return { status: r.status, ...(await r.json()) };
};
const call = (who, name, args, headers) => post(who, '/api/call', { name, args }, headers);
const bot = async (text, from = 1, secret = webhookSecret(TOKEN)) => fetch(`${BASE}/tg`, {
  method: 'POST', headers: { 'x-telegram-bot-api-secret-token': secret },
  body: JSON.stringify({ message: { text, from: { id: from, first_name: 'Аня' }, chat: { id: from, type: 'private' } } }),
});

test('вход: подпись Telegram обязательна и не подделывается', async () => {
  const ok = await call(tma(11), 'state');
  assert.equal(ok.state.balance, 100000);
  assert.equal(ok.me.name, 'Игрок11');
  assert.equal((await call(tma(11, {}, '100:OTHER'), 'state')).status, 401);
  assert.equal((await call(tma(11, { auth_date: '1700000000' }), 'state')).status, 401);
  assert.equal((await call(tma(11).replace('query_id=x', 'query_id=y'), 'state')).status, 401);
  assert.equal((await call('guest abc', 'state')).status, 401);
});

test('секреты раунда не уходят клиенту до его конца', async () => {
  const who = guest();
  const a = await call(who, 'minesStart', { stake: 1000, mines: 5 });
  const b = await call(who, 'trailStart', { stake: 1000, level: 'hard' });
  const c = await call(who, 'rocketStart', { stake: 1000, auto: 900 });
  for (const r of [a, b, c]) {
    assert.ok(r.ok, r.error);
    assert.ok(!/"(server|point|safe|cells)"/.test(JSON.stringify(r)), JSON.stringify(r));
  }
  assert.deepEqual(Object.keys(c.state.active.mines).sort(), ['mines', 'mult', 'opened', 'stake']);
  assert.match((await call(who, 'rotate', {})).error, /закончите/);
});

test('одновременные ставки не уводят баланс в минус', async () => {
  const who = guest();
  await call(who, 'state');
  const rs = await Promise.all(Array.from({ length: 12 }, () => call(who, 'minesStart', { stake: 60000, mines: 3 })));
  assert.equal(rs.filter((r) => r.ok).length, 1);
  assert.equal((await call(who, 'state')).state.balance, 40000);
  const ups = await Promise.all(Array.from({ length: 8 }, () => call(who, 'upgrade', { stake: 30000, target: 'HeartLocket-205' })));
  assert.equal(ups.filter((r) => r.ok).length, 1);
});

test('неверные ставки и параметры отклоняются и ничего не списывают', async () => {
  const who = guest();
  const bad = [
    ['plinko', { stake: -100, rows: 12, risk: 'low' }], ['plinko', { stake: 1.5, rows: 12, risk: 'low' }], ['plinko', { stake: '100', rows: 12, risk: 'low' }],
    ['plinko', { stake: 200000, rows: 12, risk: 'low' }], ['plinko', { stake: 100, rows: 99, risk: 'low' }], ['plinko', { stake: 100, rows: 12, risk: 'constructor' }],
    ['upgrade', { stake: 1500, target: 'TgHeart' }], ['upgrade', { stake: 100, target: '__proto__' }], ['upgrade', { items: [1], target: 'HeartLocket-205' }],
    ['open', { id: 'nope' }], ['open', { id: 'daily', count: 3 }], ['minesStart', { stake: 100, mines: 25 }], ['minesOpen', { cell: 0 }],
    ['rocketStart', { stake: 100, auto: 1 }], ['trailStart', { stake: 100, level: 'x' }], ['sell', { items: [5, 5] }], ['constructor', {}], ['credit', { coins: 5 }],
  ];
  for (const [name, args] of bad) {
    const r = await call(who, name, args);
    assert.equal(r.ok, false, `${name} ${JSON.stringify(args)}`);
  }
  assert.equal((await call(who, 'state')).state.balance, 100000);
});

test('деньги сходятся, а раскрытый сид повторяет каждый раунд', async () => {
  const who = guest();
  const first = await call(who, 'rotate', { client: 'my-seed' });
  const { hash, next } = first.state.seed;
  let expected = first.state.balance;
  const check = (r, delta) => { assert.ok(r.ok, r.error); expected += delta; assert.equal(r.state.balance, expected); };

  for (let i = 0; i < 6; i++) { const r = await call(who, 'plinko', { stake: 500, rows: 12, risk: 'medium' }); check(r, r.result.payout - 500); }
  for (let i = 0; i < 6; i++) { const r = await call(who, 'storm', { stake: 500 }); check(r, r.result.payout - 500); }
  for (const mode of ['double', 'bonus']) { const cost = stormCost(500, mode), r = await call(who, 'storm', { stake: 500, mode }); assert.ok(cost > 500); check(r, r.result.payout - cost); }
  assert.equal((await call(who, 'storm', { stake: 500, mode: '__proto__' })).ok, false);
  check(await call(who, 'open', { id: 'meloch', count: 3 }), -7500);
  const items = (await call(who, 'state')).state.items;
  assert.equal(items.length, 3);
  check(await call(who, 'sell', { items: [items[0].id] }), GIFT[items[0].gift].price * 100);
  assert.equal((await call(who, 'sell', { items: [items[0].id] })).ok, false);
  const up = await call(who, 'upgrade', { items: [items[1].id], target: 'HeartLocket-205' });
  check(up, 0);

  check(await call(who, 'trailStart', { stake: 1000, level: 'easy' }), -1000);
  const step = await call(who, 'trailStep');
  if (!step.result.boom) { const r = await call(who, 'trailCash'); check(r, r.result.payout); assert.equal(r.result.payout, Math.floor((1000 * 0.97) / 0.92)); }

  const end = await call(who, 'rotate', {});
  assert.equal(seedHash(end.result.revealed), hash, 'раскрыт тот сид, чей хеш показали до игры');
  assert.equal(end.state.seed.hash, next, 'следующий сид тоже был объявлен заранее');
  const { result: bets } = await call(who, 'history');
  assert.ok(bets.length >= 17);
  for (const b of bets) assert.deepEqual(play(b.game, { server: b.server, client: b.client, nonce: b.nonce }, b.params), b.result, b.game);
});

test('ракетка: взрыв и автовывод приходят вовремя', async () => {
  for (let i = 0; i < 4; i++) {
    const who = guest();
    await call(who, 'rocketStart', { stake: 1000, auto: 1.05 });
    const { result, state } = await post(who, '/api/watch', {});
    assert.equal(result.payout, result.point >= 1.05 ? 1050 : 0);
    assert.equal(state.balance, 99000 + result.payout);
    assert.equal(state.active.rocket, undefined);
  }
});

test('бонусы: раз в сутки, подстраховка только без монет', async () => {
  const who = guest();
  assert.equal((await call(who, 'daily')).state.balance, 120000);
  assert.equal((await call(who, 'daily')).ok, false);
  assert.ok((await call(who, 'open', { id: 'daily' })).ok);
  assert.equal((await call(who, 'open', { id: 'daily' })).ok, false);
  assert.equal((await call(who, 'rescue')).ok, false);
});

test('приглашение: друг +200 сразу, пригласивший +500 после 5 раундов', async () => {
  const owner = tma(500), friend = tma(501), head = { 'x-ref': `ref_${(500).toString(36)}` };
  await call(owner, 'state');
  assert.equal((await call(friend, 'state', {}, head)).state.balance, 120000);
  for (let i = 0; i < 6; i++) await call(friend, 'plinko', { stake: 100, rows: 8, risk: 'low' }, head);
  await new Promise((r) => setTimeout(r, 400));
  const { state } = await call(owner, 'state');
  assert.equal(state.balance, 150000);
  assert.equal(state.friends, 1);
});

test('бот: вебхук закрыт секретом, промокоды создаёт только админ', async () => {
  assert.equal((await bot('/start', 1, 'wrong')).status, 403);
  const start = await (await bot('/start ref_dw')).json();
  assert.equal(start.method, 'sendMessage');
  assert.match(start.reply_markup.inline_keyboard[0][0].web_app.url, /\?ref=ref_dw$/);
  assert.doesNotMatch((await (await bot('/promo LACES 500 1')).json()).text, /Промокод LACES/);
  assert.match((await (await bot('/promo LACES 500 1', 7)).json()).text, /Промокод LACES/);
  assert.equal((await call(tma(601), 'promo', { code: 'laces' })).state.balance, 150000);
  assert.match((await call(tma(601), 'promo', { code: 'laces' })).error, /уже/);
  assert.match((await call(tma(602), 'promo', { code: 'laces' })).error, /закончился/);
  assert.equal((await call(guest(), 'promo', { code: 'laces' })).ok, false);
});

test('лента показывает только настоящие выигрыши', async () => {
  const who = tma(700);
  for (let i = 0; i < 12; i++) await call(who, 'plinko', { stake: 2000, rows: 8, risk: 'low' });
  await new Promise((r) => setTimeout(r, 300));
  const live = await (await fetch(`${BASE}/api/live`, { headers: { authorization: who } })).json();
  assert.ok(live.online >= 1);
  assert.ok(live.feed.every((f) => f.mult > 1 || f.game === 'case'));
  assert.ok(live.top.every((t) => t.name !== 'Гость'));
});
