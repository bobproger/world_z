import test from 'node:test';
import assert from 'node:assert/strict';
import { createHash, createHmac, randomBytes } from 'node:crypto';
import * as E from '../public/engine.js';
import { existsSync } from 'node:fs';
import { CASES, DAILY_CASE, GIFT, GIFTS } from '../public/catalog.js';

const near = (a, b, eps, msg) => assert.ok(Math.abs(a - b) <= eps, `${msg}: ${a} вместо ${b}`);
const seeds = (nonce) => ({ server: 'test-server-seed', client: 'test-client', nonce });

test('SHA-256 и HMAC совпадают с эталонными из Node', () => {
  for (let n = 0; n < 200; n++) {
    const msg = randomBytes(n), key = randomBytes(1 + (n % 130));
    assert.equal(E.hex(E.sha256(msg)), createHash('sha256').update(msg).digest('hex'));
    assert.equal(E.hex(E.hmac(key, msg)), createHmac('sha256', key).update(msg).digest('hex'));
  }
});

test('одинаковые сиды дают одинаковый раунд, другой номер — другой', () => {
  assert.deepEqual(E.play('storm', seeds(1), { mode: 'normal' }), E.play('storm', seeds(1), { mode: 'normal' }));
  assert.notDeepEqual(E.play('storm', seeds(1), { mode: 'normal' }), E.play('storm', seeds(2), { mode: 'normal' }));
});

test('кейсы: миллион билетов, возврат 97%, у каждого приза есть шанс', () => {
  for (const c of [...CASES, DAILY_CASE]) {
    const odds = E.caseOdds(c);
    assert.equal(odds.reduce((s, o) => s + o.tickets, 0), E.TICKETS, c.id);
    assert.ok(odds.every((o) => o.tickets >= 1), c.id);
    const ev = odds.reduce((s, o) => s + (o.tickets / E.TICKETS) * GIFT[o.gift].price, 0);
    near(ev / c.price, E.RTP, 0.003, c.id);
    // Чем дороже приз, тем он реже. При равной цене округление до целых билетов даёт разницу в несколько штук.
    const sorted = [...odds].sort((a, b) => GIFT[a.gift].price - GIFT[b.gift].price);
    sorted.slice(1).forEach((o, i) => assert.ok(o.tickets <= sorted[i].tickets + (GIFT[o.gift].price === GIFT[sorted[i].gift].price ? odds.length : 0), `${c.id}: ${o.gift}`));
  }
});

test('плинко: возврат по каждой таблице от 96,9% до 97%', () => {
  for (let rows = 8; rows <= 16; rows++) for (const risk of Object.keys(E.RISKS)) {
    const p = E.plinkoProbs(rows), t = E.plinkoTable(rows, risk);
    near(p.reduce((a, b) => a + b), 1, 1e-12, 'вероятности');
    const rtp = t.reduce((s, m, k) => s + m * p[k], 0);
    assert.ok(rtp <= E.RTP + 1e-9 && rtp > E.RTP - 0.001, `${rows} ${risk}: ${rtp}`);
    t.forEach((m, k) => assert.equal(m, t[rows - k]));
  }
});

test('мины и дорога: на каждом шаге множитель × шанс = 97%', () => {
  for (let mines = 1; mines <= 24; mines++) {
    let p = 1;
    for (let k = 1; k <= 25 - mines; k++) {
      p *= (25 - mines - k + 1) / (25 - k + 1);
      near(p * E.minesMult(mines, k), E.RTP, 1e-9, `${mines}/${k}`);
    }
  }
  for (const [level, { p, steps }] of Object.entries(E.TRAIL)) {
    for (let k = 1; k <= steps; k++) near(p ** k * E.trailMult(level, k), E.RTP, 1e-9, level);
  }
});

test('шторм: точный возврат во всех режимах от 96% до 97%', () => {
  for (const [id, m] of Object.entries(E.STORM_MODES)) {
    near(m.rtp, E.stormRtp(E.STORM_SYMBOLS, m.bolt) / m.cost, 1e-12, id);
    assert.ok(m.rtp <= E.RTP && m.rtp > 0.96, `${id}: ${m.rtp}`);
  }
});

test('шторм: частота кристаллов в каждом режиме такая, как заявлено', () => {
  for (const [mode, m] of Object.entries(E.STORM_MODES)) {
    let bolts = 0; const N = 4000;
    for (let i = 0; i < N; i++) bolts += E.play('storm', seeds(i), { mode }).bolts.length;
    near(bolts / N / 30, m.bolt, 0.004, mode);
  }
});

test('частоты в сыгранных раундах сходятся с заявленными', () => {
  const N = 40000;
  let up = 0, rocket = 0, trail = 0, mine0 = 0, stormPay = 0;
  for (let i = 0; i < N; i++) {
    up += E.play('upgrade', seeds(i), { stake: 100, target: 400 }).win;
    rocket += E.play('rocket', seeds(i)).point >= 2;
    trail += E.play('trail', seeds(i), { level: 'medium' }).safe >= 3;
    mine0 += E.play('mines', seeds(i), { mines: 5 }).mines.includes(0);
  }
  near(up / N, E.RTP / 4, 0.01, 'апгрейд');
  near(rocket / N, E.RTP / 2, 0.01, 'ракетка');
  near(trail / N, 0.84 ** 3, 0.01, 'дорога');
  near(mine0 / N, 5 / 25, 0.01, 'мины');
  // У выплат «Шторма» большой разброс, поэтому сверяем частоту выигрыша одного символа.
  for (let i = 0; i < 20000; i++) stormPay += E.play('storm', seeds(i), { mode: 'normal' }).wins.some((w) => w.id === 'CloverPin-58');
  let c = (1 - 0.165) ** 30, p8 = 0;
  for (let n = 0; n <= 30; n++) { if (n >= 8) p8 += c; c *= ((30 - n) / (n + 1)) * (0.165 / 0.835); }
  near(stormPay / 20000, p8, 0.01, 'шторм');
});

test('подарки отсортированы по цене и без повторов', () => {
  assert.equal(new Set(GIFTS.map((x) => x.id)).size, GIFTS.length);
  GIFTS.slice(1).forEach((x, i) => assert.ok(x.price >= GIFTS[i].price));
});

test('у каждого подарка есть картинка, все призы и символы есть в каталоге', () => {
  for (const { id } of GIFTS) assert.ok(existsSync(new URL(`../public/art/${id}.webp`, import.meta.url)), id);
  for (const c of [...CASES, DAILY_CASE]) for (const id of c.items) assert.ok(GIFT[id], `${c.id}: ${id}`);
  for (const s of E.STORM_SYMBOLS) assert.ok(GIFT[s.id], s.id);
});
