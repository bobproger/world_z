// Главная, кейсы, бонусы, подарки, честная игра, таблица недели, правила.
import { RTP, STORM_SYMBOLS, TICKETS, caseOdds, findCase, play, seedHash, stormRtp } from './engine.js';
import { CASES, DAILY_CASE, GIFT, GIFTS } from './catalog.js';
import {
  $, $$, S, art, bindSeg, buzz, call, calm, coins, color, esc, giftCard, header, inTelegram, modal, mult, onState, pct, plural, price, run, seg, serverNow, tg, toast,
} from './core.js';
import { prize } from './games.js';

export const GAME = { upgrade: 'Апгрейд', case: 'Кейс', rocket: 'Комета', mines: 'Мины', trail: 'Тропа', plinko: 'Плинко', storm: 'Вихрь' };
const ICON = { rocket: 'flyer', mines: 'mine', trail: 'runner', plinko: 'coin', storm: 'bolt' };
const left = (ts) => { const m = Math.max(1, Math.ceil((ts - serverNow()) / 60000)); return m >= 1440 ? `${Math.floor(m / 1440)} д ${Math.floor((m % 1440) / 60)} ч` : m >= 60 ? `${Math.floor(m / 60)} ч ${m % 60} мин` : `${m} мин`; };

const feedHtml = () => `<b class="tag">LIVE</b>${S.live.feed.length ? S.live.feed.map((f) => `<div class="drop">${art(f.gift ?? ICON[f.game] ?? 'coin')}<div><div class="name">${esc(f.name)}</div><b class="green">${price(f.payout)}</b></div></div>`).join('') : '<div class="empty">Здесь появятся настоящие выигрыши игроков</div>'}`;

/* ---------- Главная ---------- */
export function home(root) {
  const slides = [
    [230, 'Кейс дня', 'Бесплатно, раз в сутки', 'Открыть', '#/case/daily', 'giftbox', 'candy'],
    [262, 'Бонус за вход', 'Каждый день больше, до 1000 монет', 'Забрать', '#/bonuses', 'hare', 'coin'],
    [205, 'Проверь сам', 'Любой раунд можно пересчитать', 'Как это работает', '#/fair', 'shield', ''],
  ];
  const tiles = [
    ['upgrade', 'Апгрейд', 'Подарок в подарок дороже', 8, 'crown'], ['storm', 'Вихрь', 'Молнии до ×500', 292, 'bolt'],
    ['rocket', 'Комета', 'Забери до отлёта', 252, 'flyer'], ['trail', 'Тропа', 'Прыгай по камням', 158, 'runner'],
    ['mines', 'Мины', 'Ищи кристаллы', 215, 'mine'], ['plinko', 'Плинко', 'Бросай шарики', 32, 'dice'],
  ];
  root.innerHTML = `<section class="hero lace" aria-label="Новости">${slides.map(([h, t, p, b, href, a, c], i) => `<div class="slide ${i ? '' : 'on'}" style="--h:${h}"><h2>${t}</h2><p>${p}</p><a class="btn auto" href="${href}">${b}</a>${c ? art(c, 'b') : ''}${art(a)}</div>`).join('')}</section>
    <div class="live" id="feed"></div><h2>Игры</h2>
    <div class="tiles">${tiles.map(([id, n, d, h, a]) => `<a class="tile" style="--h:${h}" href="#/game/${id}">${art(a)}<span>${n}<small>${d}</small></span></a>`).join('')}
      <a class="tile wide" style="--h:275" href="#/cases">${art('giftbox')}<span>Кейсы<small>${CASES.length + 1} кейсов, шанс каждого приза открыт</small></span></a>
      <a class="tile wide" style="--h:42" href="#/top">${art('trophy')}<span>Топ недели<small>Лучшие множители игроков</small></span></a></div>
    <footer><nav><a href="#/fair">Честная игра</a><a href="#/rules">Правила и шансы</a><a href="#/top">Топ недели</a></nav><p>18+. Монеты бесплатные: их нельзя купить, вывести или обменять на деньги и вещи.</p></footer>`;
  const feed = () => { $('#feed').innerHTML = feedHtml(); }; feed();
  const off = onState(() => { if (S.live !== seen) { seen = S.live; feed(); } }); let seen = S.live;
  let i = 0; const timer = calm ? 0 : setInterval(() => { const all = $$('.slide', root); all[i].classList.remove('on'); i = (i + 1) % all.length; all[i].classList.add('on'); }, 6000);
  return () => { off(); clearInterval(timer); };
}

/* ---------- Кейсы ---------- */
const caseArt = (c) => `<div class="case-art lace" style="--h:${c.hue}">${[...c.items].sort((a, b) => GIFT[b].price - GIFT[a].price).slice(0, 5).map((id) => art(id)).join('')}</div>`;
export function cases(root) {
  const ready = S.state.bonus.caseAt <= serverNow();
  root.innerHTML = `<h1>Кейсы</h1><div class="cases"><a class="case free" href="#/case/daily">${caseArt(DAILY_CASE)}<div class="case-foot"><h2>${DAILY_CASE.name}</h2><span class="mute">Призы до ${coins(150000)} монет</span><span class="pill">${ready ? 'Бесплатно' : `Через ${left(S.state.bonus.caseAt)}`}</span></div></a>${CASES.map((c) => `<a class="case" href="#/case/${c.id}">${caseArt(c)}<div class="case-foot"><span>${c.name}</span><span class="pill">${price(c.price * 100)}</span></div></a>`).join('')}</div>`;
  return () => {};
}
export function caseView(root, id) {
  const c = findCase(id); if (!c) { location.hash = '#/cases'; return () => {}; }
  const free = c.id === DAILY_CASE.id, odds = [...caseOdds(c)].sort((a, b) => b.tickets - a.tickets);
  let count = 1, spinning = false;
  // Соседи в ленте выбираются по настоящим шансам, без подставных «почти выиграл».
  const sample = () => { let t = Math.random() * TICKETS; for (const o of odds) { t -= o.tickets; if (t < 0) return o.gift; } return odds[0].gift; };
  const cell = (g) => `<div class="cell" style="--c:${color(g)}">${art(g)}</div>`;
  root.innerHTML = `${header(c.name).replace('#/"', '#/cases"')}<div class="reels" id="reels" style="--h:${c.hue}"></div>${free ? '' : `<div class="row between"><span class="mute">Сколько открыть</span><div class="row" style="gap:6px">${[1, 2, 3, 5].map((n) => `<button class="chip" data-n="${n}" aria-pressed="${n === 1}">${n}</button>`).join('')}</div></div>`}<button class="btn" id="go"></button><h2>Что внутри</h2><div class="odds">${odds.map((o) => giftCard(o.gift, `<em>${pct(o.tickets / TICKETS)}</em>`)).reverse().join('')}</div><p class="mute small">Проценты под призами — точные шансы, по ним и идёт розыгрыш. ${free ? '' : `Средняя стоимость приза — ${pct(RTP)} от цены кейса.`}</p>`;
  const width = () => (count > 2 ? 78 : 116);
  const N = 42, HIT = 36;
  const idle = () => { $('#reels').innerHTML = Array.from({ length: count }, () => { const w = width(), n = 9; return `<div class="reel" style="--w:${w}px"><div class="strip" style="transform:translateX(${innerWidthOf() / 2 - (Math.floor(n / 2) * (w + 8) + w / 2)}px)">${Array.from({ length: n }, () => cell(sample())).join('')}</div></div>`; }).join(''); };
  const innerWidthOf = () => $('#reels').clientWidth;
  const label = () => { const ready = S.state.bonus.caseAt <= serverNow(); $('#go').innerHTML = free ? (ready ? 'Открыть бесплатно' : `Следующий через ${left(S.state.bonus.caseAt)}`) : `Открыть за ${price(c.price * 100 * count)}`; $('#go').disabled = spinning || (free && !ready); };
  $$('[data-n]', root).forEach((b) => b.addEventListener('click', () => { if (spinning) return; count = Number(b.dataset.n); $$('[data-n]', root).forEach((x) => x.setAttribute('aria-pressed', x === b)); idle(); label(); }));
  $('#go').addEventListener('click', () => run(null, async () => {
    if (spinning) return; spinning = true; label();
    try {
      const won = await call('open', { id: c.id, count }), w = width(), mid = innerWidthOf() / 2;
      $('#reels').innerHTML = won.map((r) => `<div class="reel" style="--w:${w}px"><div class="strip">${Array.from({ length: N }, (_, i) => cell(i === HIT ? r.gift : sample())).join('')}</div></div>`).join('');
      await Promise.all($$('.strip', root).map((s, k) => { const from = mid - w * 2, to = mid - (HIT * (w + 8) + w * (0.25 + Math.random() * 0.5)); return s.animate([{ transform: `translateX(${from}px)` }, { transform: `translateX(${to}px)` }], { duration: calm ? 200 : 3800 + k * 350, easing: 'cubic-bezier(.1,.8,.15,1)', fill: 'forwards' }).finished; }));
      if (!root.isConnected) return;
      $$('.strip', root).forEach((s) => s.children[HIT].classList.add('hit')); buzz('success');
      prize(won, won.length > 1 ? 'Ваши призы' : 'Ваш приз');
    } finally { spinning = false; if (root.isConnected) label(); }
  }));
  idle(); label();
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
      <section class="card"><div class="item">${art('giftbox')}<div><h3>Кейс дня</h3><p class="mute small">Бесплатный приз раз в сутки</p></div><a class="btn auto" href="#/case/daily">${caseReady ? 'Открыть' : 'Смотреть'}</a></div></section>
      <section class="card"><div class="item">${art('heart')}<div><h3>Подстраховка</h3><p class="mute small">300 монет, если осталось меньше 50. Раз в 4 часа</p></div><button class="btn auto" data-do="rescue" ${rescue ? '' : 'disabled'}>${bonus.rescue && !rescue ? left(bonus.rescueAt) : 'Взять'}</button></div></section>
      <section class="card"><div class="item">${art('hare')}<div><h3>Позовите друга</h3><p class="mute small">Другу +200 сразу, вам +500 после его 5 раундов. Пришли: ${friends}</p></div></div>${link ? `<button class="btn" id="share">Пригласить</button><div class="mono">${esc(link)}</div>` : `<p class="mute small">${inTelegram ? 'Ссылка появится, когда бот будет подключён.' : 'Приглашения работают, если открыть игру через бота в Telegram.'}</p>`}</section>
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
export function gifts(root) {
  let tab = 'mine', picked = new Set();
  function draw() {
    const { items } = S.state; picked = new Set([...picked].filter((id) => items.some((i) => i.id === id)));
    const sum = (list) => list.reduce((a, i) => a + GIFT[i.gift].price * 100, 0), sel = items.filter((i) => picked.has(i.id));
    $('#body').innerHTML = tab === 'shop' ? `<p class="mute small">Купить и продать можно по одной цене, без комиссии.</p><div class="odds">${GIFTS.map((x) => giftCard(x.id, '', `data-buy="${x.id}"`, 'button')).join('')}</div>`
      : items.length ? `<div class="row between"><span>${items.length} ${plural(items.length, 'подарок', 'подарка', 'подарков')} на ${price(sum(items))}</span><button class="link" id="all">${sel.length === items.length ? 'Снять выбор' : 'Выбрать все'}</button></div><div class="odds">${items.slice(0, 200).map((i) => giftCard(i.gift, '', `data-i="${i.id}" aria-pressed="${picked.has(i.id)}"`, 'button')).join('')}</div>${sel.length ? `<div class="row" style="position:sticky;bottom:calc(var(--tabs) + 22px + var(--safe-b))"><a class="btn gold" href="#/game/upgrade/${sel.map((i) => i.id).join(',')}">Улучшить</a><button class="btn" id="sell">Продать ${coins(sum(sel))}</button></div>` : ''}`
        : `<div class="card center">${art('giftbox', 'big')}<h2>Подарков пока нет</h2><p class="mute">Откройте бесплатный кейс дня или выберите подарок на витрине.</p><a class="btn" href="#/case/daily">Кейс дня</a></div>`;
    $$('[data-i]', root).forEach((b) => b.addEventListener('click', () => { const id = Number(b.dataset.i); picked.has(id) ? picked.delete(id) : picked.add(id); buzz('tap'); draw(); }));
    $('#all')?.addEventListener('click', () => { picked = sel.length === items.length ? new Set() : new Set(items.map((i) => i.id)); draw(); });
    $('#sell')?.addEventListener('click', (e) => run(e.currentTarget, async () => { const r = await call('sell', { items: [...picked] }); toast(`Продано за ${coins(r.sum)}`); draw(); }));
    $$('[data-buy]', root).forEach((b) => b.addEventListener('click', () => {
      const id = b.dataset.buy, d = modal(`${art(id, 'big')}<div class="center"><h2>${GIFT[id].name}</h2>${price(GIFT[id].price * 100)}</div><button class="btn" id="ok">Купить за монеты</button>`, { style: `--c:${color(id)}` });
      $('#ok', d).addEventListener('click', (e) => run(e.currentTarget, async () => { await call('buy', { gift: id }); d.close(); toast('Подарок у вас'); }));
    }));
  }
  root.innerHTML = `<h1>Подарки</h1><div class="card"><div class="row between"><div><p class="mute small">Раундов сыграно</p><b>${S.state.rounds}</b></div><div><p class="mute small">Лучший множитель</p><b>${S.state.best ? mult(S.state.best) : '—'}</b></div><a class="link" href="#/fair">История</a></div></div>${seg('tab', [['mine', 'Мои'], ['shop', 'Витрина']], tab)}<div id="body" class="stack"></div>`;
  bindSeg($('#tab'), (v) => { tab = v; draw(); }); draw();
  return () => {};
}

/* ---------- Честная игра ---------- */
const describe = (b) => ({ upgrade: () => `${GIFT[b.params.gift]?.name}, шанс ${pct(b.result.chance)}`, case: () => `${findCase(b.params.id)?.name}: ${GIFT[b.result.gift]?.name}`, rocket: () => `улетела на ${mult(b.result.point)}`, mines: () => `мин: ${b.params.mines}`, trail: () => `можно было пройти: ${b.result.safe}`, plinko: () => mult(b.result.mult), storm: () => mult(b.result.mult) })[b.game]();
// Ключи в JSON приводим к одному порядку, чтобы сравнивать только значения.
const flat = (v) => JSON.stringify(v, (_, x) => (x && typeof x === 'object' && !Array.isArray(x) ? Object.fromEntries(Object.entries(x).sort()) : x));
export function fair(root) {
  let bets = [], end = false;
  const sd = () => S.state.seed;
  root.innerHTML = `<div class="row">${art('shield').replace('<img', '<img width="52" height="52"')}<h1>Честная игра</h1></div><p class="about">Итог раунда задан до ставки и не меняется после неё. Проверить это можно здесь, ваш телефон сам пересчитает раунд.</p>
    <section class="card"><h2>Текущие сиды</h2><div><p class="mute small">Хеш сида сервера (сам сид откроется при смене)</p><div class="mono" id="h"></div></div><div><p class="mute small">Хеш следующего сида</p><div class="mono" id="n"></div></div><form id="rot" class="stack"><label class="mute small" for="cs">Ваш сид, можно придумать свой</label><input class="field" id="cs" maxlength="64" autocomplete="off"><button class="btn">Сменить сиды и открыть старый</button></form></section>
    <section class="card about"><h2>Как это работает</h2><ol><li>До игры вы видите хеш, то есть отпечаток сида сервера. Подменить сид потом нельзя: отпечаток не совпадёт.</li><li>Итог = HMAC-SHA256(сид сервера, ваш сид : номер ставки : блок). Ваш сид тоже влияет, поэтому сервер не может подобрать итог под вас.</li><li>После смены старый сид открывается, и все сыгранные на нём раунды можно пересчитать.</li></ol></section>
    <section class="card"><h2>Ваши раунды</h2><div class="list" id="bets"></div><button class="btn flat" id="more">Показать ещё</button></section>`;
  const seeds = () => { $('#h').textContent = sd().hash; $('#n').textContent = sd().next; $('#cs').value = sd().client; };
  function list() {
    $('#bets').innerHTML = bets.length ? bets.map((b, i) => `<button data-b="${i}"><span class="grow"><b>${GAME[b.game]}</b><br><span class="mute small">${esc(describe(b))}</span></span><span class="num ${b.payout > b.stake ? 'green' : 'mute'}">${b.payout ? `+${coins(b.payout)}` : `−${coins(b.stake)}`}</span></button>`).join('') : '<p class="mute">Сыграйте раунд, и он появится здесь.</p>';
    $('#more').hidden = end; $$('[data-b]', root).forEach((x) => x.addEventListener('click', () => check(bets[x.dataset.b])));
  }
  function check(b) {
    if (!b.server) return modal(`<h2>${GAME[b.game]}</h2><p>Сид этого раунда ещё в игре. Нажмите «Сменить сиды и открыть старый», и раунд можно будет проверить.</p><div class="mono">Хеш: ${esc(b.hash)}</div>`);
    const okHash = seedHash(b.server) === b.hash, again = play(b.game, { server: b.server, client: b.client, nonce: b.nonce }, b.params), ok = okHash && flat(again) === flat(b.result);
    modal(`<div class="row">${art(ok ? 'shield' : 'mine').replace('<img', '<img width="58" height="58"')}<div><h2>${ok ? 'Честно' : 'Не совпало'}</h2><p class="mute small">${ok ? 'Хеш и итог раунда совпали' : okHash ? 'Итог раунда отличается' : 'Хеш сида отличается'}</p></div></div><div class="mono">Сид сервера: ${esc(b.server)}<br><br>Хеш: ${esc(b.hash)}<br><br>Ваш сид: ${esc(b.client)}<br>Номер ставки: ${b.nonce}</div><div class="mono">Пересчитано: ${esc(JSON.stringify(again))}</div>`);
  }
  const loadMore = async () => { const part = await call('history', bets.length ? { before: bets.at(-1).id } : {}); bets.push(...part); end = part.length < 30; if (root.isConnected) list(); };
  $('#more').addEventListener('click', (e) => run(e.currentTarget, loadMore));
  $('#rot').addEventListener('submit', (e) => { e.preventDefault(); run($('button', e.target), async () => { const v = $('#cs').value.trim(); await call('rotate', v === sd().client ? {} : { client: v }); seeds(); bets = []; await loadMore(); toast('Старый сид открыт, раунды можно проверить'); }); });
  seeds(); list(); $('#more').hidden = true; run(null, loadMore);
  return () => {};
}

/* ---------- Топ недели и правила ---------- */
export function top(root) {
  const draw = () => { root.innerHTML = `${header('Топ недели')}<p class="mute">Лучший множитель при ставке от 10 монет. До конца недели: ${S.live.topEnds ? left(S.live.topEnds) : '…'}. Гости в топ не попадают.</p><div class="list">${S.live.top.length ? S.live.top.map((t, i) => `<div class="${t.me ? 'me' : ''}"><b class="num" style="width:26px">${i + 1}</b><span class="grow"><b>${esc(t.name)}</b><br><span class="mute small">${GAME[t.game]}</span></span><b class="gold">${mult(t.mult)}</b></div>`).join('') : '<p class="mute">На этой неделе ещё никто не выигрывал. Место свободно.</p>'}</div>`; };
  draw(); let seen = S.live; return onState(() => { if (S.live !== seen) { seen = S.live; draw(); } });
}
export function rules(root) {
  root.innerHTML = `${header('Правила и шансы')}<section class="card about"><h2>Коротко</h2><ul><li>GiftLaces — развлечение для взрослых, 18+.</li><li>Монеты и подарки внутри игры бесплатные. Их нельзя купить, вывести или обменять на деньги, вещи и подарки Telegram.</li><li>Возврат игроку — ${pct(RTP)}, в «Вихре» — ${pct(stormRtp(STORM_SYMBOLS))}. Это значит, что на длинной дистанции монет становится меньше: серия выигрышей не меняет шансы следующего раунда.</li><li>В ленте и топе только настоящие раунды, без ботов и придуманных игроков.</li></ul></section>
    <section class="card about"><h2>Шансы</h2><p>Точные шансы открываются кнопкой «Шансы» в каждой игре и под каждым призом в кейсе.</p></section>
    <section class="card about"><h2>Если игра затягивает</h2><p>Сделайте перерыв. Если трудно остановиться и в других играх на деньги, поговорите с близким человеком или врачом.</p></section>`;
  return () => {};
}
