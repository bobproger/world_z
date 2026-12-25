// Главная, кейсы, бонусы, подарки, честная игра, таблица недели, правила.
import { PLINKO_TOP, ROCKET_MAX, RTP, STORM_MODES, TICKETS, caseOdds, findCase, play, seedHash } from './engine.js';
import { CASES, DAILY_CASE, GIFT, GIFTS } from './catalog.js';
import {
  $, $$, S, art, avatar, bindSeg, buzz, call, calm, coins, color, esc, giftCard, icon, inTelegram, modal, mult, onState, pct, plural, price, run, seg, serverNow, tg, title, toast,
} from './core.js';
import { prize } from './games.js';
import { bomb, cover, heroSky, scene } from './scenes.js';

export const GAME = { upgrade: 'Апгрейд', case: 'Кейс', rocket: 'Ракетка', mines: 'Мины', trail: 'Мишка', plinko: 'Плинко', storm: 'Шторм' };
const ICON = { rocket: 'TgRocket', mines: 'TgDiamond', trail: 'TgBear', plinko: 'TgGift', storm: 'AstralShard-58' };
const left = (ts) => { const m = Math.max(1, Math.ceil((ts - serverNow()) / 60000)); return m >= 1440 ? `${Math.floor(m / 1440)} д ${Math.floor((m % 1440) / 60)} ч` : m >= 60 ? `${Math.floor(m / 60)} ч ${m % 60} мин` : `${m} мин`; };

// Живая лента: только настоящие выигрыши. Возвращает функцию отписки.
function liveFeed(el) {
  let seen = null;
  const draw = () => {
    if (S.live === seen) return; seen = S.live;
    el.innerHTML = `<div class="tag"><b>LIVE</b><i></i></div>${seen.feed.length ? seen.feed.map((f) => { const id = f.gift ?? ICON[f.game] ?? 'TgGift'; return `<div class="drop" style="--c:${color(id)}">${art(id)}<div><div class="name">${avatar(f.name)}${esc(f.name)}</div><span class="green">${price(f.payout)}</span></div></div>`; }).join('') : '<div class="empty">Здесь появятся настоящие выигрыши игроков</div>'}`;
  };
  draw(); return onState(draw);
}

/* ---------- Главная ---------- */
export function home(root) {
  const slides = [
    ['gift', '#1a2a86', '#3f8bf5', 'Бонусы', 'за каждый вход', 'Забрать', '#/bonuses', ['ToyBear-205', 'BerryBox-7', 'LovePotion-7']],
    ['case', '#4a1a8c', '#a35cf0', 'Кейс дня', 'бесплатно раз в сутки', 'Открыть', '#/case/daily', ['TgGift', 'CandyCane-7', 'ToyBear-7']],
    ['fair', '#0f4a6e', '#2bb6b0', 'Проверь сам', 'любой раунд можно пересчитать', 'Как это', '#/fair', ['CrystalBall-7', 'HeroicHelmet-77', 'TgDiamond']],
  ];
  const tiles = [
    ['upgrade', 'Апгрейд', 'шанс до 88 %', art('HeroicHelmet-12')],
    ['storm', 'Шторм', 'кристаллы до ×500', `${art('AstralShard-77')}${art('AstralShard-140')}${art('AstralShard-58')}${art('AstralShard-260')}<em>500x</em>`],
    ['rocket', 'Ракетка', `до ×${ROCKET_MAX}`, art('TgRocket') + art('TgBear')],
    ['cases', 'Кейсы', `${CASES.length + 1} ${plural(CASES.length + 1, 'кейс', 'кейса', 'кейсов')}`, art('TgGift') + art('LightSword-7') + art('HeroicHelmet-77')],
    ['trail', 'Мишка', 'перейди дорогу', art('TgBear') + art('TgHeart')],
    ['mines', 'Мины', 'ищи алмазы', art('IonGem-140') + bomb],
    ['plinko', 'Плинко', `до ×${PLINKO_TOP}`, ''],
    ['top', 'Топ недели', 'лучшие множители', art('TgTrophy')],
  ];
  const badge = (id, note) => { const n = S.live.games?.[id]; return `<span class="badge">${n ? `<i></i>${n} ${plural(n, 'играет', 'играют', 'играют')}` : note}</span>`; };
  root.innerHTML = `<section class="hero" aria-label="Новости">${slides.map(([id, a, b, h, p, btn, href, g], i) => `<div class="slide ${i ? '' : 'on'}">${heroSky(id, a, b)}<h2>${h}</h2><p>${p}</p><a class="btn auto" href="${href}">${btn}${icon('right')}</a>${g.map((x) => art(x)).join('')}</div>`).join('')}<div class="dots">${slides.map((_, i) => `<i class="${i ? '' : 'on'}"></i>`).join('')}</div></section>
    <div class="live" id="feed"></div><div class="h"><h1 style="font-size:21px">Игры</h1><span class="on-line" id="online"></span></div>
    <div class="tiles">${tiles.map(([id, n, note, a]) => `<a class="tile t-${id}" href="${id === 'cases' || id === 'top' ? `#/${id}` : `#/game/${id}`}">${scene(id === 'trail' ? 'road' : id)}${a}<span data-g="${id}" data-note="${note}">${badge(id, note)}</span><b>${n}</b></a>`).join('')}</div>
    <footer><nav><a href="#/rules">Правила и шансы</a><a href="#/fair">Честная игра</a><a href="#/top">Топ недели</a><a href="#/gifts">Мои подарки</a></nav><p>18+. Монеты бесплатные: их нельзя купить, вывести или обменять. Подарки в игре — копии, а не настоящие подарки Telegram. Изображения подарков принадлежат Telegram.</p></footer>`;
  const off = liveFeed($('#feed'));
  const counts = () => { $('#online').textContent = S.live.online ? `${S.live.online} онлайн` : ''; $('#online').hidden = !S.live.online; $$('[data-g]', root).forEach((e) => { e.innerHTML = badge(e.dataset.g, e.dataset.note); }); };
  counts(); const off2 = onState(counts);
  let i = 0; const timer = calm ? 0 : setInterval(() => { const go = (on) => [$$('.slide', root)[i], $$('.dots i', root)[i]].forEach((e) => e.classList.toggle('on', on)); go(false); i = (i + 1) % slides.length; go(true); }, 6000);
  return () => { off(); off2(); clearInterval(timer); };
}

/* ---------- Кейсы ---------- */
const caseCover = (c) => `<div class="cover" style="--h:${c.hue}">${cover(c.id, c.hue, c.theme === 'Новый год')}${c.items.slice(0, 5).map((id) => art(id)).join('')}</div>`;
export function cases(root) {
  let theme = 'Все', sort = false, query = '';
  const themes = ['Все', ...new Set(CASES.map((c) => c.theme))];
  const card = (c) => { const free = c === DAILY_CASE; return `<a class="case" href="#/case/${c.id}">${caseCover(c)}<div class="case-foot"><span>${c.name}</span><span class="pill">${free && S.state.bonus.caseAt > serverNow() ? left(S.state.bonus.caseAt).split(' ').slice(0, 2).join(' ') : price(free ? 0 : c.price * 100)}</span></div></a>`; };
  root.innerHTML = `<h1 class="hid">Кейсы</h1><div class="live" id="feed"></div>
    <div class="big-seg" role="group"><button aria-pressed="true">${art('TgGift')}Кейсы</button><button id="shop" aria-pressed="false">${art('TgDiamond')}Витрина</button></div>
    <div class="filters"><button class="chip round" id="find" aria-label="Поиск">${icon('search')}</button><div class="scroll">${themes.map((t) => `<button class="chip" data-th="${t}" aria-pressed="${t === theme}">${t}</button>`).join('')}</div><button class="chip round" id="sort" aria-label="Сначала дешёвые" aria-pressed="false">${icon('sort')}</button></div>
    <input class="field" id="q" placeholder="Название кейса или подарка" aria-label="Поиск" autocomplete="off" hidden><div class="stack" id="body" style="gap:18px"></div>`;
  function draw() {
    const q = query.trim().toLowerCase(), all = [DAILY_CASE, ...CASES].filter((c) => !q || c.name.toLowerCase().includes(q) || c.items.some((i) => title(i).toLowerCase().includes(q)));
    const grid = (list) => `<div class="cases">${list.map(card).join('')}</div>`, by = (l) => (sort ? [...l].sort((a, b) => a.price - b.price) : l);
    $('#body').innerHTML = !all.length ? '<p class="mute center">Ничего не нашлось</p>'
      : q || sort || theme !== 'Все' ? grid(by(all.filter((c) => theme === 'Все' || c.theme === theme)))
        : themes.slice(1).map((t) => { const list = CASES.filter((c) => c.theme === t), show = t === themes[1] ? [DAILY_CASE, ...list] : list; return `<section class="stack"><div class="h"><h2>${t}</h2><button class="link" data-all="${t}">Все ${list.length}${icon('right')}</button></div>${grid(show.slice(0, 4))}</section>`; }).join('');
    $$('[data-all]', root).forEach((b) => b.addEventListener('click', () => { pick(b.dataset.all); scrollTo({ top: 0 }); }));
  }
  const pick = (t) => { theme = t; $$('[data-th]', root).forEach((b) => { const on = b.dataset.th === t; b.setAttribute('aria-pressed', on); if (on) b.scrollIntoView({ block: 'nearest', inline: 'center' }); }); draw(); };
  $$('[data-th]', root).forEach((b) => b.addEventListener('click', () => { buzz('tap'); pick(b.dataset.th); }));
  $('#sort').addEventListener('click', (e) => { sort = !sort; e.currentTarget.setAttribute('aria-pressed', sort); draw(); });
  $('#find').addEventListener('click', () => { const f = $('#q'); f.hidden = !f.hidden; if (f.hidden) { f.value = query = ''; draw(); } else f.focus(); });
  $('#q').addEventListener('input', (e) => { query = e.target.value; pick('Все'); });
  $('#shop').addEventListener('click', () => { location.hash = '#/gifts/shop'; });
  const off = liveFeed($('#feed')); draw();
  return off;
}
export function caseView(root, id) {
  const c = findCase(id); if (!c) { location.hash = '#/cases'; return () => {}; }
  const free = c.id === DAILY_CASE.id, odds = [...caseOdds(c)].sort((a, b) => GIFT[b.gift].price - GIFT[a.gift].price);
  let count = 1, spinning = false;
  // Соседи в ленте выбираются по настоящим шансам, без подставных «почти выиграл».
  const sample = () => { let t = Math.random() * TICKETS; for (const o of odds) { t -= o.tickets; if (t < 0) return o.gift; } return odds[0].gift; };
  const cell = (g) => `<div class="cell" style="--c:${color(g)}">${art(g).replace(' loading="lazy"', '')}</div>`;
  root.innerHTML = `<section class="case-page" style="--h:${c.hue}"><div id="show">${caseCover(c)}</div><div class="reels" id="reels" hidden></div><h1>${c.name}</h1>
    <div class="stack"><div class="row"><button class="btn flat" id="demo">Демо</button><button class="btn flat" id="list">Состав</button></div>${free ? '' : `<div class="seg" role="group" aria-label="Сколько открыть">${[1, 2, 3, 5].map((n) => `<button data-n="${n}" aria-pressed="${n === 1}">×${n}</button>`).join('')}</div>`}<button class="btn" id="go"></button></div></section>
    <section class="stack" id="inside"><div class="center"><h2>Что может выпасть</h2><p class="mute small" style="margin-top:5px">Проценты — точные шансы, по ним идёт розыгрыш.${free ? '' : ` В среднем возвращается ${pct(RTP)} цены.`}</p></div><div class="odds">${odds.map((o) => giftCard(o.gift, pct(o.tickets / TICKETS))).join('')}</div></section>
    <section class="stack"><h2>Ещё кейсы</h2><div class="cases">${CASES.filter((x) => x.id !== c.id && (free || x.theme === c.theme)).slice(0, 4).map((x) => `<a class="case" href="#/case/${x.id}">${caseCover(x)}<div class="case-foot"><span>${x.name}</span><span class="pill">${price(x.price * 100)}</span></div></a>`).join('')}</div></section>`;
  const N = 42, HIT = 36, width = () => (count > 2 ? 78 : 112);
  const label = () => { const ready = S.state.bonus.caseAt <= serverNow(); $('#go').innerHTML = free ? (ready ? 'Открыть бесплатно' : `Следующий через ${left(S.state.bonus.caseAt)}`) : `Открыть за ${price(c.price * 100 * count)}`; $('#go').disabled = spinning || (free && !ready); $('#demo').disabled = spinning; };
  async function spin(list) {
    $('#show').hidden = true; $('#reels').hidden = false;
    const w = width(), mid = $('#reels').clientWidth / 2;
    $('#reels').innerHTML = list.map((g) => `<div class="reel" style="--w:${w}px"><div class="strip">${Array.from({ length: N }, (_, i) => cell(i === HIT ? g : sample())).join('')}</div></div>`).join('');
    await Promise.all($$('.strip', root).map((s, k) => { const from = mid - w * 2, to = mid - (HIT * (w + 8) + w * (0.25 + Math.random() * 0.5)); return s.animate([{ transform: `translateX(${from}px)` }, { transform: `translateX(${to}px)` }], { duration: calm ? 200 : 3800 + k * 350, easing: 'cubic-bezier(.1,.8,.15,1)', fill: 'forwards' }).finished; }));
    if (root.isConnected) $$('.strip', root).forEach((s) => s.children[HIT].classList.add('hit'));
  }
  const busy = (fn) => () => run(null, async () => { if (spinning) return; spinning = true; label(); try { await fn(); } finally { spinning = false; if (root.isConnected) label(); } });
  const reset = () => { $('#show').hidden = false; $('#reels').hidden = true; };
  $$('[data-n]', root).forEach((b) => b.addEventListener('click', () => { if (spinning) return; count = Number(b.dataset.n); $$('[data-n]', root).forEach((x) => x.setAttribute('aria-pressed', x === b)); reset(); label(); }));
  $('#list').addEventListener('click', () => $('#inside').scrollIntoView({ behavior: calm ? 'auto' : 'smooth' }));
  $('#go').addEventListener('click', busy(async () => {
    const won = await call('open', { id: c.id, count });
    await spin(won.map((r) => r.gift));
    if (!root.isConnected) return;
    buzz('success'); prize(won, won.length > 1 ? 'Ваши призы' : 'Ваш приз', free ? null : (won.reduce((a, r) => a + GIFT[r.gift].price, 0) / (c.price * won.length)));
  }));
  // Демо крутится по тем же шансам, но приз не начисляется.
  $('#demo').addEventListener('click', busy(async () => {
    const list = Array.from({ length: count }, sample); await spin(list);
    if (root.isConnected) toast(`Демо: ${list.length > 1 ? `призы на ${coins(list.reduce((a, g) => a + GIFT[g].price * 100, 0))} монет` : title(list[0])}. Не начисляется`);
  }));
  label();
  return () => {};
}

/* ---------- Бонусы ---------- */
const STREAK = [200, 250, 300, 400, 500, 650, 1000];
export function bonuses(root) {
  function draw() {
    const { bonus, friends } = S.state, link = S.me?.code && S.live.bot ? `https://t.me/${S.live.bot}?start=${S.me.code}` : null;
    const rescue = bonus.rescue && bonus.rescueAt <= serverNow(), caseReady = bonus.caseAt <= serverNow();
    const doneToday = !bonus.ready, passed = doneToday && bonus.day === 0 ? 7 : bonus.day;
    root.innerHTML = `<h1>Бонусы</h1>
      <section class="card"><h2>Вход каждый день</h2><div class="days">${STREAK.map((v, i) => `<div class="${i < passed ? 'done' : i === passed && bonus.ready ? 'now' : ''}"><small>${i + 1} день</small>${i < passed ? '✓' : v}</div>`).join('')}</div><button class="btn gold" data-do="daily" ${bonus.ready ? '' : 'disabled'}>${bonus.ready ? `Забрать ${STREAK[passed % 7]} монет` : `Следующий через ${left(bonus.nextAt)}`}</button></section>
      <section class="card"><div class="item">${art('TgGift')}<div><h3>Кейс дня</h3><p class="mute small">Бесплатный приз раз в сутки</p></div><a class="btn auto" href="#/case/daily">${caseReady ? 'Открыть' : 'Смотреть'}</a></div></section>
      <section class="card"><div class="item">${art('TgHeart')}<div><h3>Подстраховка</h3><p class="mute small">300 монет, если осталось меньше 50. Раз в 4 часа</p></div><button class="btn auto" data-do="rescue" ${rescue ? '' : 'disabled'}>${bonus.rescue && !rescue ? left(bonus.rescueAt) : 'Взять'}</button></div></section>
      <section class="card"><div class="item">${art('ToyBear-7')}<div><h3>Позовите друга</h3><p class="mute small">Другу +200 сразу, вам +500 после его 5 раундов. Пришли: ${friends}</p></div></div>${link ? `<button class="btn" id="share">Пригласить</button><div class="mono">${esc(link)}</div>` : `<p class="mute small">${inTelegram ? 'Ссылка появится, когда бот будет подключён.' : 'Приглашения работают, если открыть игру через бота в Telegram.'}</p>`}</section>
      <section class="card"><h3>Промокод</h3><form class="row" id="promo"><input class="field" name="code" autocomplete="off" autocapitalize="characters" maxlength="24" placeholder="Введите код" aria-label="Промокод"><button class="btn auto">Ввести</button></form></section>`;
    $$('[data-do]', root).forEach((b) => b.addEventListener('click', () => run(b, async () => { const r = await call(b.dataset.do); toast(`+${coins(r.sum)} монет`); buzz('success'); draw(); })));
    $('#promo').addEventListener('submit', (e) => { e.preventDefault(); const f = e.target; run($('button', f), async () => { const r = await call('promo', { code: f.code.value }); toast(`Промокод принят: +${coins(r.sum)}`); draw(); }); });
    $('#share')?.addEventListener('click', async () => {
      const url = `https://t.me/share/url?url=${encodeURIComponent(link)}&text=${encodeURIComponent('GiftLaces: игры и кейсы с подарками на бесплатные монеты. Тебе +200 на старте')}`;
      if (tg?.openTelegramLink) tg.openTelegramLink(url); else open(url, '_blank', 'noopener');
    });
  }
  draw(); let bot = S.live.bot;
  const off = onState(() => { if (S.live.bot !== bot) { bot = S.live.bot; draw(); } });
  return off;
}

/* ---------- Подарки ---------- */
export function gifts(root, param) {
  let tab = param === 'shop' ? 'shop' : 'mine', picked = new Set();
  function draw() {
    const { items } = S.state; picked = new Set([...picked].filter((id) => items.some((i) => i.id === id)));
    const sum = (list) => list.reduce((a, i) => a + GIFT[i.gift].price * 100, 0), sel = items.filter((i) => picked.has(i.id));
    $('#body').innerHTML = tab === 'shop' ? `<p class="mute small">Купить и продать можно по одной цене, без комиссии. Это игровые копии: настоящий подарок в Telegram вы не получите.</p><div class="odds">${GIFTS.map((x) => giftCard(x.id, '', `data-buy="${x.id}"`, 'button')).join('')}</div>`
      : items.length ? `<div class="row between"><span>${items.length} ${plural(items.length, 'подарок', 'подарка', 'подарков')} на ${price(sum(items))}</span><button class="link" id="all">${sel.length === items.length ? 'Снять выбор' : 'Выбрать все'}</button></div><div class="odds">${items.slice(0, 200).map((i) => giftCard(i.gift, '', `data-i="${i.id}" aria-pressed="${picked.has(i.id)}"`, 'button')).join('')}</div>${sel.length ? `<div class="row stick"><a class="btn gold" href="#/game/upgrade/${sel.map((i) => i.id).join(',')}">Улучшить</a><button class="btn" id="sell">Продать ${coins(sum(sel))}</button></div>` : ''}`
        : `<div class="card center">${art('TgGift', 'big')}<h2>Подарков пока нет</h2><p class="mute">Откройте бесплатный кейс дня или выберите подарок на витрине.</p><a class="btn" href="#/case/daily">Кейс дня</a></div>`;
    $$('[data-i]', root).forEach((b) => b.addEventListener('click', () => { const id = Number(b.dataset.i); picked.has(id) ? picked.delete(id) : picked.add(id); buzz('tap'); draw(); }));
    $('#all')?.addEventListener('click', () => { picked = sel.length === items.length ? new Set() : new Set(items.map((i) => i.id)); draw(); });
    $('#sell')?.addEventListener('click', (e) => run(e.currentTarget, async () => { const r = await call('sell', { items: [...picked] }); toast(`Продано за ${coins(r.sum)}`); draw(); }));
    $$('[data-buy]', root).forEach((b) => b.addEventListener('click', () => {
      const id = b.dataset.buy, d = modal(`<div class="win-card"><div class="pic">${art(id)}</div><span>${title(id)}</span>${price(GIFT[id].price * 100)}</div><button class="btn" id="ok">Купить за монеты</button>`, { style: `--c:${color(id)}` });
      $('#ok', d).addEventListener('click', (e) => run(e.currentTarget, async () => { await call('buy', { gift: id }); d.close(); toast('Подарок у вас'); }));
    }));
  }
  root.innerHTML = `<h1>Подарки</h1><div class="card"><div class="row between"><div><p class="mute small">Раундов сыграно</p><b>${S.state.rounds}</b></div><div><p class="mute small">Лучший множитель</p><b>${S.state.best ? mult(S.state.best) : '—'}</b></div><a class="link" href="#/fair">История</a></div></div>${seg('tab', [['mine', 'Мои'], ['shop', 'Витрина']], tab)}<div id="body" class="stack"></div>`;
  bindSeg($('#tab'), (v) => { tab = v; draw(); }); draw();
  return () => {};
}

/* ---------- Честная игра ---------- */
const describe = (b) => ({ upgrade: () => `${title(b.params.gift)}, шанс ${pct(b.result.chance)}`, case: () => `${findCase(b.params.id).name}: ${title(b.result.gift)}`, rocket: () => `улетела на ${mult(b.result.point)}`, mines: () => `мин: ${b.params.mines}`, trail: () => `можно было пройти: ${b.result.safe}`, plinko: () => mult(b.result.mult), storm: () => `${b.params.mode === 'normal' ? '' : `${STORM_MODES[b.params.mode].name}: `}${mult(b.result.mult)}` })[b.game]();
// Ключи в JSON приводим к одному порядку, чтобы сравнивать только значения.
const flat = (v) => JSON.stringify(v, (_, x) => (x && typeof x === 'object' && !Array.isArray(x) ? Object.fromEntries(Object.entries(x).sort()) : x));
export function fair(root) {
  let bets = [], end = false;
  const sd = () => S.state.seed;
  const point = (h, t, g) => `<section class="card info-card"><div><h2 style="font-size:17px">${h}</h2><p class="mute small" style="margin-top:6px">${t}</p></div>${art(g)}</section>`;
  root.innerHTML = `<h1>Честная игра</h1><p class="about">Итог раунда задан до ставки и не меняется после неё. Проверить это можно здесь: ваш телефон сам пересчитает раунд.</p>
    ${point('Итог задан заранее', 'До игры вы видите хеш, то есть отпечаток сида сервера, и хеш следующего. Подменить сид потом нельзя: отпечаток не совпадёт.', 'CrystalBall-7')}${point('Участвует ваш сид', 'В расчёте есть ваш сид и номер ставки, поэтому сервер не может подобрать итог под вас.', 'CupidCharm-7')}
    <p class="mute small">Как получается итог (HMAC-SHA256)</p><div class="card mono formula"><span><b>Сид сервера</b> + <b>Ваш сид</b> + <b>Номер ставки</b> = <b>Итог</b></span></div>
    <section class="card"><h2>Текущие сиды</h2><div><p class="mute small">Хеш сида сервера (сам сид откроется при смене)</p><div class="mono" id="h"></div></div><div><p class="mute small">Хеш следующего сида</p><div class="mono" id="n"></div></div><form id="rot" class="stack"><label class="mute small" for="cs">Ваш сид, можно придумать свой</label><input class="field" id="cs" maxlength="64" autocomplete="off"><button class="btn">Сменить сиды и открыть старый</button></form></section>
    <section class="card"><h2>Ваши раунды</h2><div class="list" id="bets"></div><button class="btn flat" id="more">Показать ещё</button></section>`;
  const seeds = () => { $('#h').textContent = sd().hash; $('#n').textContent = sd().next; $('#cs').value = sd().client; };
  function list() {
    $('#bets').innerHTML = bets.length ? bets.map((b, i) => `<button data-b="${i}"><span class="grow"><b>${GAME[b.game]}</b><br><span class="mute small">${esc(describe(b))}</span></span><span class="num ${b.payout > b.stake ? 'green' : 'mute'}">${b.payout ? `+${coins(b.payout)}` : `−${coins(b.stake)}`}</span></button>`).join('') : '<p class="mute">Сыграйте раунд, и он появится здесь.</p>';
    $('#more').hidden = end; $$('[data-b]', root).forEach((x) => x.addEventListener('click', () => check(bets[x.dataset.b])));
  }
  function check(b) {
    if (!b.server) return modal(`<h2>${GAME[b.game]}</h2><p>Сид этого раунда ещё в игре. Нажмите «Сменить сиды и открыть старый», и раунд можно будет проверить.</p><div class="mono">Хеш: ${esc(b.hash)}</div>`);
    const okHash = seedHash(b.server) === b.hash, again = play(b.game, { server: b.server, client: b.client, nonce: b.nonce }, b.params), ok = okHash && flat(again) === flat(b.result);
    modal(`<div class="row"><span class="${ok ? 'green' : 'red'}" style="font-size:44px;display:flex">${icon(ok ? 'shield' : 'x')}</span><div><h2>${ok ? 'Честно' : 'Не совпало'}</h2><p class="mute small">${ok ? 'Хеш и итог раунда совпали' : okHash ? 'Итог раунда отличается' : 'Хеш сида отличается'}</p></div></div><div class="mono">Сид сервера: ${esc(b.server)}<br><br>Хеш: ${esc(b.hash)}<br><br>Ваш сид: ${esc(b.client)}<br>Номер ставки: ${b.nonce}</div><div class="mono">Пересчитано: ${esc(JSON.stringify(again))}</div>`);
  }
  const loadMore = async () => { const part = await call('history', bets.length ? { before: bets.at(-1).id } : {}); bets.push(...part); end = part.length < 30; if (root.isConnected) list(); };
  $('#more').addEventListener('click', (e) => run(e.currentTarget, loadMore));
  $('#rot').addEventListener('submit', (e) => { e.preventDefault(); run($('button', e.target), async () => { const v = $('#cs').value.trim(); await call('rotate', v === sd().client ? {} : { client: v }); seeds(); bets = []; await loadMore(); toast('Старый сид открыт, раунды можно проверить'); }); });
  seeds(); list(); $('#more').hidden = true; run(null, loadMore);
  return () => {};
}

/* ---------- Топ недели и правила ---------- */
export function top(root) {
  const draw = () => { root.innerHTML = `<h1>Топ недели</h1><p class="mute">Лучший множитель при ставке от 10 монет. До конца недели: ${S.live.topEnds ? left(S.live.topEnds) : '…'}. Гости в топ не попадают.</p><div class="list">${S.live.top.length ? S.live.top.map((t, i) => `<div class="${t.me ? 'me' : ''}"><b class="num" style="width:22px">${i + 1}</b>${avatar(t.name)}<span class="grow"><b>${esc(t.name)}</b><br><span class="mute small">${GAME[t.game]}</span></span><b class="gold">${mult(t.mult)}</b></div>`).join('') : '<p class="mute">На этой неделе ещё никто не выигрывал. Место свободно.</p>'}</div>`; };
  draw(); let seen = S.live; return onState(() => { if (S.live !== seen) { seen = S.live; draw(); } });
}
export function rules(root) {
  root.innerHTML = `<h1>Правила и шансы</h1><section class="card about"><h2>Коротко</h2><ul><li>GiftLaces — развлечение для взрослых, 18+.</li><li>Монеты и подарки внутри игры бесплатные. Их нельзя купить, вывести или обменять на деньги, вещи и настоящие подарки Telegram.</li><li>Подарки в игре — копии. Названия и картинки взяты из Telegram и принадлежат ему, цены примерные. GiftLaces не связан с Telegram.</li><li>Возврат игроку — ${pct(RTP)}, в «Шторме» — от ${pct(Math.min(...Object.values(STORM_MODES).map((m) => m.rtp)))} до ${pct(Math.max(...Object.values(STORM_MODES).map((m) => m.rtp)))} в зависимости от режима. Это значит, что на длинной дистанции монет становится меньше: серия выигрышей не меняет шансы следующего раунда.</li><li>В ленте и топе только настоящие раунды, без ботов и придуманных игроков.</li></ul></section>
    <section class="card about"><h2>Шансы</h2><p>Точные шансы открываются знаком вопроса в каждой игре и написаны на каждом призе в кейсе.</p></section>
    <section class="card about"><h2>Если игра затягивает</h2><p>Сделайте перерыв. Если трудно остановиться и в других играх на деньги, поговорите с близким человеком или врачом.</p></section>`;
  return () => {};
}
