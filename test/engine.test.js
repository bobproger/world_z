import test from 'node:test';
import assert from 'node:assert/strict';
import { createHash, createHmac, randomBytes } from 'node:crypto';
import * as E from '../public/engine.js';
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
  assert.deepEqual(E.play('storm', seeds(1)), E.play('storm', seeds(1)));
  assert.notDeepEqual(E.play('storm', seeds(1)), E.play('storm', seeds(2)));
});

test('кейсы: миллион билетов, возврат 97%, у каждого приза есть шанс', () => {
  for (const c of [...CASES, DAILY_CASE]) {
    const odds = E.caseOdds(c);
    assert.equal(odds.reduce((s, o) => s + o.tickets, 0), E.TICKETS, c.id);
    assert.ok(odds.every((o) => o.tickets >= 1), c.id);
    const ev = odds.reduce((s, o) => s + (o.tickets / E.TICKETS) * GIFT[o.gift].price, 0);
    near(ev / c.price, E.RTP, 0.003, c.id);
    // Чем дороже приз, тем он реже.
    const sorted = [...odds].sort((a, b) => GIFT[a.gift].price - GIFT[b.gift].price);
    sorted.slice(1).forEach((o, i) => assert.ok(o.tickets <= sorted[i].tickets, `${c.id}: ${o.gift}`));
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

test('мины и тропа: на каждом шаге множитель × шанс = 97%', () => {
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

test('вихрь: точный возврат от 96% до 97%', () => {
  const rtp = E.stormRtp(E.STORM_SYMBOLS);
  assert.ok(rtp <= E.RTP && rtp > 0.96, String(rtp));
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
  near(rocket / N, E.RTP / 2, 0.01, 'комета');
  near(trail / N, 0.84 ** 3, 0.01, 'тропа');
  near(mine0 / N, 5 / 25, 0.01, 'мины');
  // У выплат «Вихря» большой разброс, поэтому сверяем частоту выигрыша одного символа.
  for (let i = 0; i < 20000; i++) stormPay += E.play('storm', seeds(i)).wins.some((w) => w.id === 'clover');
  let c = (1 - 0.165) ** 30, p8 = 0;
  for (let n = 0; n <= 30; n++) { if (n >= 8) p8 += c; c *= ((30 - n) / (n + 1)) * (0.165 / 0.835); }
  near(stormPay / 20000, p8, 0.01, 'вихрь');
});

test('подарки отсортированы по цене и без повторов', () => {
  assert.equal(new Set(GIFTS.map((x) => x.id)).size, GIFTS.length);
  GIFTS.slice(1).forEach((x, i) => assert.ok(x.price > GIFTS[i].price));
});
