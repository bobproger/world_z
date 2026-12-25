// Один игрок = один Durable Object. Все операции с балансом синхронны и идут одной
// транзакцией, поэтому два одновременных запроса не потратят одни и те же монеты.
import { DurableObject } from 'cloudflare:workers';
import {
  MINES_CELLS, RISKS, ROCKET_MAX, STORM_MODES, TRAIL, UNIT, UPGRADE_MIN,
  findCase, hex, minesMult, play, rocketAt, rocketTime, seedHash, stormCost, trailMult,
} from '../public/engine.js';
import { DAILY_CASE, GIFT } from '../public/catalog.js';

const DAY = 86_400_000;
export const RULES = {
  start: 1000, // монет новичку
  streak: [200, 250, 300, 400, 500, 650, 1000], // ежедневный бонус по дням подряд
  rescue: { below: 50, give: 300, every: 4 * 3_600_000 }, // подстраховка, если монеты кончились
  refFriend: 200, refOwner: 500, refRounds: 5, // приглашения
  minBet: 1, maxBet: 100_000,
  keepBets: 300,
};

class GameError extends Error {}
const fail = (msg) => { throw new GameError(msg); };
const int = (v, lo, hi, msg) => (Number.isInteger(v) && v >= lo && v <= hi ? v : fail(msg));
const newSeed = () => hex(crypto.getRandomValues(new Uint8Array(32)));
const dayOf = (ts) => Math.floor(ts / DAY);

export class Player extends DurableObject {
  constructor(ctx, env) {
    super(ctx, env);
    this.sql = ctx.storage.sql;
    this.sql.exec(`
      CREATE TABLE IF NOT EXISTS state (id INTEGER PRIMARY KEY CHECK (id = 1), json TEXT NOT NULL);
      CREATE TABLE IF NOT EXISTS items (id INTEGER PRIMARY KEY AUTOINCREMENT, gift TEXT NOT NULL, ts INTEGER NOT NULL);
      CREATE TABLE IF NOT EXISTS bets (id INTEGER PRIMARY KEY AUTOINCREMENT, ts INTEGER, game TEXT, stake INTEGER, payout INTEGER,
        hash TEXT, client TEXT, nonce INTEGER, params TEXT, result TEXT);
      CREATE TABLE IF NOT EXISTS seeds (hash TEXT PRIMARY KEY, server TEXT NOT NULL);`);
    const row = this.sql.exec('SELECT json FROM state').toArray()[0];
    this.s = row ? JSON.parse(row.json) : null;
  }

  /* ---------- Вход ---------- */

  async call(user, name, args = {}) {
    const handler = Object.hasOwn(HANDLERS, name) ? HANDLERS[name] : null;
    if (!handler) return { ok: false, error: 'Неизвестное действие' };
    this.events = [];
    this.tx(() => { this.init(user); this.settleRocket(); });
    try {
      const result = this.tx(() => handler.call(this, args, user));
      return { ok: true, result, ...this.out() };
    } catch (e) {
      if (e instanceof GameError) return { ok: false, error: e.message, ...this.out() };
      throw e;
    }
  }

  // Ждёт конца полёта кометы и возвращает итог, чтобы игрок увидел взрыв вовремя.
  async watch(user) {
    this.events = [];
    for (let a; (a = this.s?.active.rocket); ) {
      const wait = this.rocketEnd(a) - Date.now();
      if (wait <= 0) this.tx(() => this.settleRocket());
      else await new Promise((r) => setTimeout(r, Math.min(wait, 20_000)));
    }
    if (!this.s) this.tx(() => this.init(user));
    return { ok: true, result: this.s.lastRocket, ...this.out() };
  }

  // Начисление извне (промокод, приглашённый друг).
  async credit(user, coins, note) {
    this.events = [];
    this.tx(() => { this.init(user); this.s.balance += coins * UNIT; if (note === 'ref') this.s.friends++; });
    return this.out();
  }

  tx(fn) {
    const before = JSON.stringify(this.s);
    try {
      return this.ctx.storage.transactionSync(() => {
        const r = fn();
        const json = JSON.stringify(this.s);
        if (json !== before) this.sql.exec('INSERT INTO state (id, json) VALUES (1, ?) ON CONFLICT (id) DO UPDATE SET json = excluded.json', json);
        return r;
      });
    } catch (e) { this.s = JSON.parse(before); throw e; }
  }

  init(user) {
    if (!this.s) {
      const ref = user.ref && user.ref !== user.id && !user.guest ? user.ref : null;
      this.s = {
        created: Date.now(), balance: (RULES.start + (ref ? RULES.refFriend : 0)) * UNIT,
        seed: { server: newSeed(), next: newSeed(), client: newSeed().slice(0, 16), nonce: 0 },
        active: {}, bonusDay: 0, streak: 0, caseAt: 0, rescueAt: 0, rounds: 0, best: 0, ref, friends: 0, lastRocket: null,
      };
      this.events.push({ kind: 'new' });
    }
  }

  out() {
    const events = this.events; this.events = [];
    return { state: this.view(), events };
  }

  view() {
    const s = this.s, now = Date.now(), today = dayOf(now);
    const items = this.sql.exec('SELECT id, gift FROM items ORDER BY id DESC').toArray();
    const { rocket, mines, trail } = s.active;
    const streak = s.bonusDay >= today - 1 ? s.streak : 0;
    return {
      now, balance: s.balance, items, rounds: s.rounds, best: s.best, friends: s.friends,
      seed: { hash: seedHash(s.seed.server), next: seedHash(s.seed.next), client: s.seed.client, nonce: s.seed.nonce },
      bonus: {
        day: streak % 7, ready: s.bonusDay < today, nextAt: (today + 1) * DAY, caseAt: s.caseAt + DAY,
        rescue: this.worth(items) < RULES.rescue.below * UNIT && !rocket && !mines && !trail, rescueAt: s.rescueAt + RULES.rescue.every,
      },
      active: {
        rocket: rocket && { stake: rocket.stake, auto: rocket.auto, start: rocket.start },
        mines: mines && { stake: mines.stake, mines: mines.params.mines, opened: mines.opened, mult: minesMult(mines.params.mines, mines.opened.length) },
        trail: trail && { stake: trail.stake, level: trail.params.level, step: trail.step, mult: trailMult(trail.params.level, trail.step) },
      },
    };
  }

  worth(items) { return items.reduce((a, i) => a + GIFT[i.gift].price * UNIT, this.s.balance); }

  /* ---------- Общие части раундов ---------- */

  pay(stake, price = stake) {
    int(stake, RULES.minBet * UNIT, RULES.maxBet * UNIT, `Ставка от ${RULES.minBet} до ${RULES.maxBet} монет`);
    if (price > this.s.balance) fail('Не хватает монет');
    this.s.balance -= price;
  }
  roll(game, params) {
    const { server, client } = this.s.seed, nonce = this.s.seed.nonce++;
    return { nonce, params, result: play(game, { server, client, nonce }, params) };
  }
  finish(game, stake, payout, round, gift) {
    const { seed } = this.s;
    this.sql.exec('INSERT INTO bets (ts, game, stake, payout, hash, client, nonce, params, result) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)',
      Date.now(), game, stake, payout, seedHash(seed.server), seed.client, round.nonce, JSON.stringify(round.params), JSON.stringify(round.result));
    this.sql.exec('DELETE FROM bets WHERE id <= (SELECT MAX(id) FROM bets) - ?', RULES.keepBets);
    const mult = stake ? payout / stake : 0;
    this.s.rounds++;
    this.s.best = Math.max(this.s.best, mult);
    if (payout > stake && payout >= 20 * UNIT) this.events.push({ kind: 'win', game, gift, mult, payout, rated: stake >= 10 * UNIT });
    if (this.s.ref && this.s.rounds === RULES.refRounds) this.events.push({ kind: 'ref', to: this.s.ref });
  }
  cash(game, a, mult) {
    const payout = Math.floor(a.stake * mult + 1e-6);
    this.s.balance += payout;
    this.finish(game, a.stake, payout, a);
    delete this.s.active[game];
    return { payout, mult };
  }
  lose(game, a) { this.finish(game, a.stake, 0, a); delete this.s.active[game]; }
  begin(game, stake, params, extra) {
    if (this.s.active[game]) fail('Сначала закончите текущий раунд');
    this.pay(stake);
    this.s.active[game] = { stake, ...this.roll(game, params), ...extra };
  }
  current(game) { return this.s.active[game] ?? fail('Раунд уже закончен'); }
  gain(gift) { return this.sql.exec('INSERT INTO items (gift, ts) VALUES (?, ?) RETURNING id', gift, Date.now()).one().id; }
  takeItems(ids) {
    if (!Array.isArray(ids) || !ids.length || ids.length > 500 || new Set(ids).size !== ids.length) fail('Выберите подарки');
    return ids.reduce((sum, id) => {
      const row = this.sql.exec('DELETE FROM items WHERE id = ? RETURNING gift', int(id, 1, 2 ** 50, 'Подарок не найден')).toArray()[0] ?? fail('Подарок не найден');
      return sum + GIFT[row.gift].price * UNIT;
    }, 0);
  }

  /* ---------- Ракетка ---------- */

  rocketEnd(a) { return a.start + rocketTime(Math.min(a.auto, a.result.point)); }
  settleRocket() {
    const a = this.s.active.rocket;
    if (!a || Date.now() < this.rocketEnd(a)) return;
    if (a.auto <= a.result.point) this.endRocket(a, a.auto);
    else { this.lose('rocket', a); this.s.lastRocket = { point: a.result.point, payout: 0, stake: a.stake }; }
  }
  endRocket(a, mult) {
    const { payout } = this.cash('rocket', a, mult);
    this.s.lastRocket = { point: a.result.point, payout, mult, stake: a.stake };
    return this.s.lastRocket;
  }
}

const HANDLERS = {
  state() { return null; },

  upgrade({ items, stake, target }) {
    const gift = (Object.hasOwn(GIFT, target) && GIFT[target]) || fail('Выберите цель');
    const price = gift.price * UNIT;
    const total = items?.length ? this.takeItems(items) : (this.pay(stake), stake);
    if (price < total * UPGRADE_MIN) fail('Цель должна быть дороже ставки хотя бы в 1,1 раза');
    const round = this.roll('upgrade', { stake: total, target: price, gift: target });
    const { win } = round.result;
    const item = win ? this.gain(target) : null;
    this.finish('upgrade', total, win ? price : 0, round, target);
    return { ...round.result, gift: target, item };
  },

  open({ id, count = 1 }) {
    const c = findCase(id) ?? fail('Кейс не найден');
    int(count, 1, 5, 'За раз можно открыть до 5 кейсов');
    const free = c.id === DAILY_CASE.id;
    if (free) {
      if (count > 1 || Date.now() < this.s.caseAt + DAY) fail('Кейс дня открывается раз в сутки');
      this.s.caseAt = Date.now();
    }
    return Array.from({ length: count }, () => {
      const stake = free ? 0 : c.price * UNIT;
      if (!free) this.pay(stake);
      const round = this.roll('case', { id });
      const { gift } = round.result;
      const item = this.gain(gift);
      this.finish('case', stake, GIFT[gift].price * UNIT, round, gift);
      return { gift, item };
    });
  },

  buy({ gift }) {
    if (!Object.hasOwn(GIFT, gift)) fail('Подарок не найден');
    const price = GIFT[gift].price * UNIT;
    if (price > this.s.balance) fail('Не хватает монет');
    this.s.balance -= price;
    return { item: this.gain(gift), gift };
  },
  sell({ items }) {
    const sum = this.takeItems(items);
    this.s.balance += sum;
    return { sum };
  },

  rocketStart({ stake, auto }) {
    const limit = auto == null ? ROCKET_MAX : auto;
    if (!(typeof limit === 'number' && limit >= 1.01 && limit <= ROCKET_MAX)) fail(`Автовывод от 1,01 до ${ROCKET_MAX}`);
    this.begin('rocket', stake, {}, { auto: Math.round(limit * 100) / 100, start: Date.now() });
  },
  rocketCash() {
    const a = this.s.active.rocket;
    if (!a) return this.s.lastRocket ?? fail('Раунд уже закончен');
    const mult = Math.min(rocketAt(Date.now() - a.start), a.auto);
    if (mult < 1.01) fail('Ракета ещё не взлетела');
    return this.endRocket(a, mult);
  },

  minesStart({ stake, mines }) {
    int(mines, 1, MINES_CELLS - 1, 'Мин может быть от 1 до 24');
    this.begin('mines', stake, { mines }, { opened: [] });
  },
  minesOpen({ cell }) {
    const a = this.current('mines');
    int(cell, 0, MINES_CELLS - 1, 'Нет такой клетки');
    if (a.opened.includes(cell)) fail('Клетка уже открыта');
    const all = a.result.mines;
    if (all.includes(cell)) { this.lose('mines', a); return { cell, boom: true, mines: all }; }
    a.opened.push(cell);
    if (a.opened.length + all.length === MINES_CELLS) return { cell, mines: all, ...this.cash('mines', a, minesMult(all.length, a.opened.length)) };
    return { cell };
  },
  minesCash() {
    const a = this.current('mines');
    if (!a.opened.length) fail('Откройте хотя бы одну клетку');
    return { mines: a.result.mines, ...this.cash('mines', a, minesMult(a.params.mines, a.opened.length)) };
  },

  trailStart({ stake, level }) {
    if (!Object.hasOwn(TRAIL, level)) fail('Выберите сложность');
    this.begin('trail', stake, { level }, { step: 0 });
  },
  trailStep() {
    const a = this.current('trail'), { level } = a.params;
    if (a.step >= a.result.safe) { this.lose('trail', a); return { step: a.step + 1, boom: true }; }
    a.step++;
    if (a.step === TRAIL[level].steps) return { step: a.step, ...this.cash('trail', a, trailMult(level, a.step)) };
    return { step: a.step };
  },
  trailCash() {
    const a = this.current('trail');
    if (!a.step) fail('Сделайте хотя бы один прыжок');
    return { safe: a.result.safe, ...this.cash('trail', a, trailMult(a.params.level, a.step)) };
  },

  plinko({ stake, rows, risk }) {
    int(rows, 8, 16, 'Рядов может быть от 8 до 16');
    if (!Object.hasOwn(RISKS, risk)) fail('Выберите риск');
    return instant.call(this, 'plinko', stake, { rows, risk });
  },
  storm({ stake, mode = 'normal' }) {
    if (!Object.hasOwn(STORM_MODES, mode)) fail('Выберите режим');
    return instant.call(this, 'storm', stake, { mode }, stormCost(stake, mode));
  },

  daily() {
    const s = this.s, today = dayOf(Date.now());
    if (s.bonusDay >= today) fail('Бонус уже получен, следующий — завтра');
    s.streak = s.bonusDay === today - 1 ? s.streak + 1 : 1;
    s.bonusDay = today;
    const sum = RULES.streak[(s.streak - 1) % 7] * UNIT;
    s.balance += sum;
    return { sum };
  },
  rescue() {
    const { below, give, every } = RULES.rescue, s = this.s;
    if (Object.keys(s.active).length || this.worth(this.sql.exec('SELECT gift FROM items').toArray()) >= below * UNIT) fail(`Доступно, когда монет и подарков меньше чем на ${below}`);
    if (Date.now() < s.rescueAt + every) fail('Подстраховка доступна раз в 4 часа');
    s.rescueAt = Date.now();
    s.balance += give * UNIT;
    return { sum: give * UNIT };
  },

  // Раскрывает текущий сид сервера и включает следующий, хеш которого уже был показан.
  rotate({ client }) {
    if (Object.keys(this.s.active).length) fail('Сначала закончите начатые раунды');
    const next = client ? String(client).trim() : newSeed().slice(0, 16);
    if (!/^[\w-]{1,64}$/.test(next)) fail('Сид: до 64 латинских букв, цифр, «-» и «_»');
    const { seed } = this.s;
    this.sql.exec('INSERT OR IGNORE INTO seeds (hash, server) VALUES (?, ?)', seedHash(seed.server), seed.server);
    this.sql.exec('DELETE FROM seeds WHERE hash NOT IN (SELECT hash FROM bets) AND hash != ?', seedHash(seed.server));
    const revealed = seed.server;
    this.s.seed = { server: seed.next, next: newSeed(), client: next, nonce: 0 };
    return { revealed };
  },
  history({ before }) {
    const last = Number.isInteger(before) ? before : Number.MAX_SAFE_INTEGER;
    return this.sql.exec('SELECT b.*, s.server FROM bets b LEFT JOIN seeds s ON s.hash = b.hash WHERE b.id < ? ORDER BY b.id DESC LIMIT 30', last)
      .toArray().map((b) => ({ ...b, params: JSON.parse(b.params), result: JSON.parse(b.result) }));
  },
};

// price — сколько списать, если раунд стоит дороже самой ставки (режимы «Шторма»).
function instant(game, stake, params, price = stake) {
  this.pay(stake, price);
  const round = this.roll(game, params);
  const payout = Math.floor(stake * round.result.mult + 1e-6);
  this.s.balance += payout;
  this.finish(game, price, payout, round);
  return { ...round.result, payout };
}
