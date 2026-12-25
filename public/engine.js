// Игровой движок GiftLaces.
// Один и тот же файл считает раунд на сервере и проверяет его в браузере игрока,
// поэтому «проверка честности» — это повтор раунда тем же кодом, а не картинка.
import { GIFTS, CASES, DAILY_CASE } from './catalog.js';

// Возврат игроку: в среднем 97% ставок возвращается выигрышами. Показывается в интерфейсе.
export const RTP = 0.97;
// Все суммы хранятся в сотых долях монеты, чтобы округление не съедало выигрыш.
export const UNIT = 100;

/* ---------- SHA-256 / HMAC: синхронно и одинаково в браузере, Workers и Node ---------- */

const K = new Uint32Array(64);
const H0 = new Uint32Array(8);
for (let n = 2, i = 0; i < 64; n++) {
  let prime = true;
  for (let d = 2; d * d <= n; d++) if (n % d === 0) { prime = false; break; }
  if (!prime) continue;
  const frac = (x) => ((x - Math.floor(x)) * 0x100000000) >>> 0;
  if (i < 8) H0[i] = frac(Math.sqrt(n));
  K[i++] = frac(Math.cbrt(n));
}

export const utf8 = (s) => new TextEncoder().encode(s);
export const hex = (bytes) => Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');

export function sha256(input) {
  const msg = typeof input === 'string' ? utf8(input) : input;
  const size = ((msg.length + 8) >> 6) * 64 + 64;
  const buf = new Uint8Array(size);
  buf.set(msg);
  buf[msg.length] = 0x80;
  const view = new DataView(buf.buffer);
  view.setUint32(size - 8, Math.floor((msg.length * 8) / 0x100000000));
  view.setUint32(size - 4, (msg.length * 8) >>> 0);
  const h = Uint32Array.from(H0);
  const w = new Uint32Array(64);
  const rot = (x, n) => (x >>> n) | (x << (32 - n));
  for (let off = 0; off < size; off += 64) {
    for (let i = 0; i < 16; i++) w[i] = view.getUint32(off + i * 4);
    for (let i = 16; i < 64; i++) {
      const a = w[i - 15], b = w[i - 2];
      w[i] = w[i - 16] + w[i - 7] + (rot(a, 7) ^ rot(a, 18) ^ (a >>> 3)) + (rot(b, 17) ^ rot(b, 19) ^ (b >>> 10));
    }
    let [a, b, c, d, e, f, g, k] = h;
    for (let i = 0; i < 64; i++) {
      const t1 = (k + (rot(e, 6) ^ rot(e, 11) ^ rot(e, 25)) + ((e & f) ^ (~e & g)) + K[i] + w[i]) | 0;
      const t2 = ((rot(a, 2) ^ rot(a, 13) ^ rot(a, 22)) + ((a & b) ^ (a & c) ^ (b & c))) | 0;
      k = g; g = f; f = e; e = (d + t1) | 0; d = c; c = b; b = a; a = (t1 + t2) | 0;
    }
    [a, b, c, d, e, f, g, k].forEach((v, i) => { h[i] += v; });
  }
  const out = new Uint8Array(32);
  h.forEach((v, i) => new DataView(out.buffer).setUint32(i * 4, v));
  return out;
}

export function hmac(key, msg) {
  let k = typeof key === 'string' ? utf8(key) : key;
  const m = typeof msg === 'string' ? utf8(msg) : msg;
  if (k.length > 64) k = sha256(k);
  const inner = new Uint8Array(64 + m.length).fill(0x36, 0, 64);
  const outer = new Uint8Array(96).fill(0x5c, 0, 64);
  for (let i = 0; i < k.length; i++) { inner[i] ^= k[i]; outer[i] ^= k[i]; }
  inner.set(m, 64);
  outer.set(sha256(inner), 64);
  return sha256(outer);
}

/* ---------- Случайность раунда ---------- */

export const seedHash = (serverSeed) => hex(sha256(serverSeed));

// Поток чисел [0, 1): HMAC-SHA256(сид сервера, "сид клиента:номер ставки:блок"), по 4 байта на число.
export function rng(serverSeed, clientSeed, nonce) {
  let block = 0, pos = 32, bytes;
  return () => {
    if (pos === 32) { bytes = hmac(serverSeed, `${clientSeed}:${nonce}:${block++}`); pos = 0; }
    const v = ((bytes[pos] << 24) | (bytes[pos + 1] << 16) | (bytes[pos + 2] << 8) | bytes[pos + 3]) >>> 0;
    pos += 4;
    return v / 0x100000000;
  };
}

/* ---------- Апгрейд ---------- */

export const UPGRADE_MIN = 1.1;
// Шанс = возврат × ставка ÷ цена цели.
export const upgradeChance = (stake, target) => (RTP * stake) / target;

/* ---------- Кейсы ---------- */

export const TICKETS = 1_000_000;
const giftPrice = Object.fromEntries(GIFTS.map((g) => [g.id, g.price]));
const oddsCache = new Map();

// Подбирает билеты так, чтобы средняя стоимость приза была RTP × цена кейса.
// Возвращает [{ gift, tickets }], сумма билетов — ровно миллион.
export function caseOdds(c) {
  if (oddsCache.has(c.id)) return oddsCache.get(c.id);
  const prices = c.items.map((id) => giftPrice[id]);
  const probs = (a) => {
    const w = prices.map((p) => p ** -a), s = w.reduce((x, y) => x + y);
    return w.map((x) => x / s);
  };
  const ev = (ps) => ps.reduce((s, p, i) => s + p * prices[i], 0);
  let lo = -3, hi = 8;
  for (let i = 0; i < 80; i++) {
    const mid = (lo + hi) / 2;
    if (ev(probs(mid)) > RTP * c.price) lo = mid; else hi = mid;
  }
  const tickets = probs(hi).map((p) => Math.max(1, Math.round(p * TICKETS)));
  const cheapest = prices.indexOf(Math.min(...prices));
  tickets[cheapest] += TICKETS - tickets.reduce((a, b) => a + b);
  const odds = c.items.map((gift, i) => ({ gift, tickets: tickets[i] }));
  oddsCache.set(c.id, odds);
  return odds;
}
export const findCase = (id) => (id === DAILY_CASE.id ? DAILY_CASE : CASES.find((c) => c.id === id));

/* ---------- Ракетка (краш) ---------- */

export const ROCKET_MAX = 1000;
const ROCKET_SPEED = 0.13; // рост множителя: e^(0.13 · секунды)
export const rocketAt = (ms) => Math.floor(Math.exp((ROCKET_SPEED * Math.max(0, ms)) / 1000) * 100 + 1e-9) / 100;
export const rocketTime = (mult) => (Math.log(mult) / ROCKET_SPEED) * 1000;

/* ---------- Мины ---------- */

export const MINES_CELLS = 25;
export function minesMult(mines, opened) {
  let m = RTP;
  for (let i = 0; i < opened; i++) m *= (MINES_CELLS - i) / (MINES_CELLS - mines - i);
  return opened ? m : 1;
}

/* ---------- Мишка на дороге ---------- */

export const TRAIL = {
  easy: { name: 'Лёгкая', p: 0.92, steps: 14 },
  medium: { name: 'Средняя', p: 0.84, steps: 12 },
  hard: { name: 'Тяжёлая', p: 0.72, steps: 10 },
  hardcore: { name: 'Хардкор', p: 0.5, steps: 8 },
};
export const trailMult = (level, step) => (step ? RTP / TRAIL[level].p ** step : 1);

/* ---------- Плинко ---------- */

export const RISKS = { low: 'Низкий', medium: 'Средний', high: 'Высокий' };
export function plinkoProbs(rows) {
  const p = [2 ** -rows];
  for (let k = 1; k <= rows; k++) p.push((p[k - 1] * (rows - k + 1)) / k);
  return p;
}
const plinkoCache = new Map();
export function plinkoTable(rows, risk) {
  const key = rows + risk;
  if (plinkoCache.has(key)) return plinkoCache.get(key);
  const probs = plinkoProbs(rows);
  const r = { low: 2.2, medium: 4, high: 6.4 }[risk] * Math.sqrt(rows / 12);
  const raw = probs.map((_, k) => Math.exp(r * (Math.abs(k - rows / 2) / (rows / 2)) ** 1.4));
  const scale = (RTP * 100) / raw.reduce((s, m, k) => s + m * probs[k], 0);
  const t = raw.map((m) => Math.floor(m * scale));
  // Остаток от округления вниз возвращаем игроку, начиная с самых частых лунок.
  let left = RTP * 100 - t.reduce((s, m, k) => s + m * probs[k], 0);
  for (let k = Math.floor(rows / 2); k >= 0; k--) {
    const pair = k === rows - k ? probs[k] : probs[k] * 2;
    const add = Math.min(k ? 1 : Math.ceil(t[0] * 0.1), Math.floor(left / pair));
    if (add < 1) continue;
    t[k] += add;
    if (k !== rows - k) t[rows - k] += add;
    left -= add * pair;
  }
  const table = t.map((m) => m / 100);
  plinkoCache.set(key, table);
  return table;
}

// Самый большой множитель во всех таблицах.
export const PLINKO_TOP = Math.floor(Math.max(...[8, 9, 10, 11, 12, 13, 14, 15, 16].map((r) => plinkoTable(r, 'high')[0])));

/* ---------- Шторм (поле 6×5, платит любое место от 8 одинаковых) ---------- */

export const STORM = { cols: 6, rows: 5, cells: 30, min: 8 };
const STORM_BASE = [
  ['CloverPin-58', 0.165, [0.3, 0.8, 2.5]], ['GingerCookie-205', 0.155, [0.4, 1, 3.5]],
  ['WitchHat-58', 0.145, [0.5, 1.3, 5]], ['IonGem-140', 0.135, [0.7, 1.8, 8]],
  ['DurovsCap-58', 0.12, [1, 3, 14]], ['HeroicHelmet-77', 0.105, [1.6, 5, 24]],
  ['HeartLocket-205', 0.09, [2.8, 9, 45]], ['PlushPepe-77', 0.065, [6, 20, 120]],
];
const BOLT_VALUES = [[2, 0.5], [3, 0.25], [5, 0.15], [10, 0.07], [25, 0.02], [100, 0.0098], [500, 0.0002]];
const tier = (n) => (n >= 12 ? 2 : n >= 10 ? 1 : 0);
// Режимы отличаются только частотой кристаллов с множителем. Остальные символы делят оставшееся место.
const MODES = { normal: ['Обычная игра', 0.02], double: ['Двойной шанс', 0.04], bonus: ['Гроза', 0.16] };

// Точный средний возврат по таблице выплат (без симуляции) при частоте кристаллов bolt.
export function stormRtp(symbols, bolt) {
  const boltMean = BOLT_VALUES.reduce((s, [v, p]) => s + v * p, 0), k = (1 - bolt) / symbols.reduce((s, x) => s + x.p, 0);
  let total = 0;
  for (const { p: base, pays } of symbols) {
    const p = base * k;
    let c = (1 - p) ** STORM.cells; // вероятность ровно n таких символов
    for (let n = 0; n <= STORM.cells; n++) {
      if (n >= STORM.min) {
        const rest = STORM.cells - n, q = bolt / (1 - p);
        total += c * pays[tier(n)] * ((1 - q) ** rest + rest * q * boltMean);
      }
      c *= ((STORM.cells - n) / (n + 1)) * (p / (1 - p));
    }
  }
  return total;
}
export const STORM_SYMBOLS = (() => {
  const base = STORM_BASE.map(([id, p, pays]) => ({ id, p, pays }));
  const k = RTP / stormRtp(base, MODES.normal[1]);
  return base.map((s) => ({ ...s, pays: s.pays.map((x) => Math.floor(x * k * 100) / 100) }));
})();
// cost — во сколько раз дороже спин. Цена подобрана так, чтобы возврат во всех режимах был одинаковым.
export const STORM_MODES = Object.fromEntries(Object.entries(MODES).map(([id, [name, bolt]]) => {
  const rtp = stormRtp(STORM_SYMBOLS, bolt), cost = id === 'normal' ? 1 : Math.ceil((rtp / stormRtp(STORM_SYMBOLS, MODES.normal[1])) * 100) / 100;
  return [id, { name, bolt, cost, rtp: rtp / cost }];
}));
export const stormCost = (stake, mode) => Math.ceil(stake * STORM_MODES[mode].cost - 1e-6);

/* ---------- Один раунд ---------- */

// Полный итог раунда по сидам, номеру ставки и параметрам игры.
export function play(game, { server, client, nonce }, params = {}) {
  const next = rng(server, client, nonce);
  switch (game) {
    case 'upgrade': {
      const roll = next(), chance = upgradeChance(params.stake, params.target);
      return { roll, chance, win: roll < chance };
    }
    case 'case': {
      const ticket = Math.floor(next() * TICKETS);
      let edge = 0;
      for (const o of caseOdds(findCase(params.id))) {
        edge += o.tickets;
        if (ticket < edge) return { ticket, gift: o.gift };
      }
      throw new Error('ticket out of range');
    }
    case 'rocket':
      // P(точка ≥ x) = RTP / x
      return { point: Math.min(ROCKET_MAX, Math.max(1, Math.floor((RTP / (1 - next())) * 100) / 100)) };
    case 'mines': {
      const cells = Array.from({ length: MINES_CELLS }, (_, i) => i);
      for (let i = 0; i < params.mines; i++) {
        const j = i + Math.floor(next() * (MINES_CELLS - i));
        [cells[i], cells[j]] = [cells[j], cells[i]];
      }
      return { mines: cells.slice(0, params.mines).sort((a, b) => a - b) };
    }
    case 'trail': {
      const { p, steps } = TRAIL[params.level];
      let safe = 0;
      while (safe < steps && next() < p) safe++;
      return { safe };
    }
    case 'plinko': {
      const path = Array.from({ length: params.rows }, () => (next() < 0.5 ? 0 : 1));
      const slot = path.reduce((a, b) => a + b, 0);
      return { path, slot, mult: plinkoTable(params.rows, params.risk)[slot] };
    }
    case 'storm': {
      const grid = [], bolts = [], { bolt } = STORM_MODES[params.mode], k = (1 - bolt) / STORM_SYMBOLS.reduce((a, s) => a + s.p, 0);
      for (let i = 0; i < STORM.cells; i++) {
        let f = next(), id = 'bolt';
        for (const s of STORM_SYMBOLS) { if (f < s.p * k) { id = s.id; break; } f -= s.p * k; }
        if (id === 'bolt') {
          let v = next(), value = BOLT_VALUES[0][0];
          for (const [x, p] of BOLT_VALUES) { if (v < p) { value = x; break; } v -= p; }
          bolts.push({ cell: i, value });
        }
        grid.push(id);
      }
      const wins = [];
      for (const s of STORM_SYMBOLS) {
        const count = grid.filter((g) => g === s.id).length;
        if (count >= STORM.min) wins.push({ id: s.id, count, pay: s.pays[tier(count)] });
      }
      const boost = bolts.reduce((a, b) => a + b.value, 0) || 1;
      const mult = Math.round(wins.reduce((a, w) => a + w.pay, 0) * boost * 100) / 100;
      return { grid, bolts, wins, boost, mult };
    }
    default:
      throw new Error('unknown game');
  }
}
