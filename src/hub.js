// Общее для всех игроков: живая лента, онлайн, таблица недели, промокоды, статистика.
// Здесь только настоящие раунды: выдуманных игроков и выигрышей в ленте нет.
import { DurableObject } from 'cloudflare:workers';

const WEEK = 7 * 86_400_000;
const ONLINE_MS = 30_000;
// Недели начинаются в понедельник 00:00 UTC (1 января 1970 — четверг).
const weekOf = (ts) => Math.floor((ts + 3 * 86_400_000) / WEEK);

export class Hub extends DurableObject {
  constructor(ctx, env) {
    super(ctx, env);
    this.sql = ctx.storage.sql;
    this.sql.exec(`
      CREATE TABLE IF NOT EXISTS feed (id INTEGER PRIMARY KEY AUTOINCREMENT, ts INTEGER, name TEXT, game TEXT, gift TEXT, mult REAL, payout INTEGER);
      CREATE TABLE IF NOT EXISTS top (week INTEGER, player TEXT, name TEXT, game TEXT, mult REAL, PRIMARY KEY (week, player));
      CREATE TABLE IF NOT EXISTS players (id TEXT PRIMARY KEY, ts INTEGER);
      CREATE TABLE IF NOT EXISTS promo (code TEXT PRIMARY KEY, coins INTEGER, uses INTEGER);
      CREATE TABLE IF NOT EXISTS promo_used (code TEXT, player TEXT, PRIMARY KEY (code, player));
      CREATE TABLE IF NOT EXISTS meta (k TEXT PRIMARY KEY, v TEXT);`);
    this.seen = new Map();
  }

  push(user, events) {
    const now = Date.now(), week = weekOf(now);
    for (const e of events) {
      if (e.kind === 'new') this.sql.exec('INSERT OR IGNORE INTO players VALUES (?, ?)', user.id, now);
      if (e.kind !== 'win') continue;
      this.sql.exec('INSERT INTO feed (ts, name, game, gift, mult, payout) VALUES (?, ?, ?, ?, ?, ?)', now, user.name, e.game, e.gift ?? null, e.mult, e.payout);
      // Гости в таблицу недели не попадают: иначе её легко накрутить новыми вкладками.
      if (e.rated && !user.guest) this.sql.exec(`INSERT INTO top VALUES (?, ?, ?, ?, ?) ON CONFLICT (week, player)
        DO UPDATE SET name = excluded.name, game = excluded.game, mult = excluded.mult WHERE excluded.mult > top.mult`, week, user.id, user.name, e.game, e.mult);
    }
    this.sql.exec('DELETE FROM feed WHERE id <= (SELECT MAX(id) FROM feed) - 60');
    this.sql.exec('DELETE FROM top WHERE week < ?', week - 1);
  }

  // game — игра, которая сейчас открыта у игрока: по ней считается «N играют».
  live(id, game) {
    const now = Date.now(), games = {};
    if (id) this.seen.set(id, { t: now, game });
    for (const [k, v] of this.seen) {
      if (v.t < now - ONLINE_MS) this.seen.delete(k);
      else if (v.game) games[v.game] = (games[v.game] ?? 0) + 1;
    }
    const week = weekOf(now);
    return {
      online: this.seen.size, games,
      feed: this.sql.exec('SELECT id, name, game, gift, mult, payout FROM feed ORDER BY id DESC LIMIT 25').toArray(),
      top: this.sql.exec('SELECT player = ? AS me, name, game, mult FROM top WHERE week = ? ORDER BY mult DESC LIMIT 50', id ?? '', week).toArray(),
      topEnds: (week + 1) * WEEK - 3 * 86_400_000,
      bot: this.meta('bot'),
    };
  }

  meta(k, v) {
    if (v !== undefined) this.sql.exec('INSERT INTO meta VALUES (?, ?) ON CONFLICT (k) DO UPDATE SET v = excluded.v', k, v);
    return this.sql.exec('SELECT v FROM meta WHERE k = ?', k).toArray()[0]?.v ?? null;
  }

  promoCreate(code, coins, uses) {
    this.sql.exec('INSERT INTO promo VALUES (?, ?, ?) ON CONFLICT (code) DO UPDATE SET coins = excluded.coins, uses = excluded.uses', code, coins, uses);
  }
  promoUse(code, player) {
    const p = this.sql.exec('SELECT coins, uses FROM promo WHERE code = ?', code).toArray()[0];
    if (!p) return { error: 'Такого промокода нет' };
    if (this.sql.exec('SELECT 1 FROM promo_used WHERE code = ? AND player = ?', code, player).toArray().length) return { error: 'Вы уже использовали этот промокод' };
    if (p.uses < 1) return { error: 'Промокод закончился' };
    this.sql.exec('INSERT INTO promo_used VALUES (?, ?)', code, player);
    this.sql.exec('UPDATE promo SET uses = uses - 1 WHERE code = ?', code);
    return { coins: p.coins };
  }

  stats() {
    const n = (q, ...a) => this.sql.exec(q, ...a).one().n;
    return {
      online: this.live().online,
      players: n("SELECT COUNT(*) n FROM players WHERE id LIKE 'tg:%'"),
      guests: n("SELECT COUNT(*) n FROM players WHERE id LIKE 'g:%'"),
      today: n('SELECT COUNT(*) n FROM players WHERE ts > ?', Date.now() - 86_400_000),
    };
  }
}
