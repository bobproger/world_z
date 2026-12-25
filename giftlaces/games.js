// Экраны игр. Каждая функция рисует экран в root и возвращает функцию очистки.
import {
  MINES_CELLS, RISKS, ROCKET_MAX, RTP, STORM_MODES, STORM_SYMBOLS, TRAIL, UPGRADE_MIN,
  minesMult, plinkoProbs, plinkoTable, rocketAt, stormCost, trailMult, upgradeChance,
} from './engine.js';
import { GIFT, GIFTS, RARITY } from './catalog.js';
import {
  $, $$, S, Stop, art, balance, bar, bindSeg, bindStake, bindStepper, buzz, call, calm, coins, color, esc, getStake, giftCard,
  hide, icon, load, modal, mult, onState, pct, price, run, save, seg, serverNow, sleep, stakeBox, stepper, title, toast, toggle, watch,
} from './core.js';
import { bomb, night } from './scenes.js';

const rtpNote = `<p class="mute small">Возврат игроку: ${pct(RTP)}. Из каждых 100 поставленных монет в среднем возвращается ${RTP * 100}.</p>`;
const info = (root, html) => $('#info', root).addEventListener('click', () => modal(html));

/* ================= Апгрейд ================= */
export function upgrade(root, param) {
  let picked = (param ? param.split(',').map(Number) : []).filter((id) => S.state.items.some((i) => i.id === id));
  let target = null, want = 8, busy = false, cheap = true, fast = load('fast') === '1';
  const usable = () => S.state.items.filter((i) => picked.includes(i.id));
  const stakeNow = () => (picked.length ? usable().reduce((a, i) => a + GIFT[i.gift].price * 100, 0) : getStake());
  const listNow = () => { const st = stakeNow(); return GIFTS.filter((g) => g.price * 100 >= st * UPGRADE_MIN); };
  const chanceOf = (g) => upgradeChance(Math.max(stakeNow(), 100), g.price * 100);

  root.innerHTML = `<div class="up-live" id="ups"></div>
    <div class="dial-box">${bar('Апгрейд', `<button class="ib" id="fast" role="switch" aria-checked="${fast}" aria-label="Быстрая прокрутка">${icon('fast')}</button>`)}<div class="dial" id="dial"><div class="ticks"></div><div class="arc"></div><img id="aim" alt=""><div class="hand"><svg viewBox="0 0 34 44" aria-hidden="true"><path d="M17 2 32 41 17 32 2 41Z" fill="#fff3c9" stroke="#c98f1e" stroke-width="2.5" stroke-linejoin="round"/><path d="M17 8v22L7 36Z" fill="#fff"/></svg></div></div></div>
    <div class="ch"><span>Шанс улучшения</span><span class="chance num" id="chance"></span></div>
    <div class="pair"><button class="slot" id="from"></button><div class="slot to" id="to"></div>${icon('arrow')}</div>
    <div id="cash">${stakeBox()}</div>
    <div class="row xs">${[2, 4, 8].map((v) => `<button class="chip" data-x="${v}">×${v}</button>`).join('')}<button class="link" id="all">Все подарки ${icon('arrow')}</button></div>
    <div class="slide-x"><output id="mx" for="rng"></output><input type="range" id="rng" min="0" max="1" step="1" aria-label="Множитель"></div>
    <div class="scroll aims" id="near" aria-label="Ближайшие цели"></div>
    <div class="h" id="pick"><h2>Выберите цель</h2><button class="chip row" id="sort" style="gap:6px"></button></div><div class="odds" id="targets"></div>
    <div class="stick"><button class="btn gold" id="go">${icon('up2')}Улучшить</button></div>`;

  // Лента апгрейдов: настоящие выигрыши других игроков.
  let seen = null;
  const ups = () => {
    if (S.live === seen) return; seen = S.live;
    const list = seen.feed.filter((f) => f.game === 'upgrade').slice(0, 3);
    $('#ups').innerHTML = `<b>LIVE</b>${list.length ? list.map((f) => `<div class="drop" style="--c:${color(f.gift)}"><div>${price(f.payout)}<span class="gold">${mult(f.mult)}</span></div></div>`).join('') : '<div class="empty">Улучшений пока не было, начните первым</div>'}`;
  };
  const autoTarget = () => { const st = stakeNow(), list = listNow(); target = list.length ? list.reduce((a, b) => (Math.abs(b.price * 100 - st * want) < Math.abs(a.price * 100 - st * want) ? b : a)).id : null; };
  const choose = (id, w) => { if (busy) return; target = id; want = w ?? (GIFT[id].price * 100) / Math.max(1, stakeNow()); buzz('tap'); draw(); };
  function draw(full = true) {
    const st = stakeNow(), list = listNow(), at = list.findIndex((g) => g.id === target), g = GIFT[target], ch = g && st >= 100 ? chanceOf(g) : 0, half = ch * 180, mine = usable();
    $('#chance').textContent = pct(ch);
    $('.arc', root).style.background = `conic-gradient(from ${180 - half}deg, var(--gold) 0 ${half * 2}deg, #41455c ${half * 2}deg 360deg)`;
    $('#aim').src = `art/${target ?? 'TgGift'}.webp`;
    $('#from').innerHTML = `<small>${mine.length > 1 ? 'Ваши подарки' : mine.length ? 'Ваш подарок' : 'Ваша ставка'}</small>${mine.length ? art(mine[0].gift) : icon('star')}<span><b>${mine.length > 1 ? `${mine.length} шт.` : mine.length ? title(mine[0].gift) : 'Монеты'}</b>${price(st)}</span>`;
    $('#from').style.setProperty('--c', mine.length ? color(mine[0].gift) : '');
    $('#to').innerHTML = `<small>Хочу получить</small>${g ? `${art(target)}<span><b>${title(target)}</b>${price(g.price * 100)}</span>` : '<span>Дороже подарка нет</span>'}`;
    $('#to').style.setProperty('--c', g ? color(target) : '');
    $('#cash').hidden = mine.length > 0;
    const m = g ? (g.price * 100) / Math.max(1, st) : 0;
    $('#mx').textContent = g ? mult(m) : '—';
    const rng = $('#rng'); rng.max = Math.max(1, list.length - 1); rng.value = Math.max(0, at); rng.disabled = busy || list.length < 2; rng.style.setProperty('--v', `${list.length > 1 ? (Math.max(0, at) / (list.length - 1)) * 100 : 0}%`);
    $$('[data-x]', root).forEach((c) => { c.disabled = busy || !list.length; });
    const from = Math.max(0, Math.min(at - 1, list.length - 7)), short = (x) => `×${x >= 10 ? coins(Math.round(x) * 100) : (Math.round(x * 10) / 10).toString().replace('.', ',')}`;
    $('#near').innerHTML = list.slice(from, from + 7).map((x) => `<button class="gift" style="--c:${color(x.id)}" data-t="${x.id}" aria-label="${esc(title(x.id))}" aria-pressed="${x.id === target}">${art(x.id)}${short((x.price * 100) / Math.max(1, st))}</button>`).join('');
    if (full) $('#targets').innerHTML = (cheap ? list : [...list].reverse()).map((x) => giftCard(x.id, pct(chanceOf(x)), `data-t="${x.id}"`, 'button')).join('');
    $('#sort').innerHTML = `${icon('sort')}${cheap ? 'Дешёвые' : 'Дорогие'}`;
    $$('[data-t]', root).forEach((b) => { b.setAttribute('aria-pressed', b.dataset.t === target); b.onclick = () => choose(b.dataset.t); });
    $('#go').disabled = busy || !target || st < 100;
  }
  bindStake(root, () => { autoTarget(); draw(); });
  $$('[data-x]', root).forEach((b) => b.addEventListener('click', () => { if (busy) return; want = Number(b.dataset.x); autoTarget(); buzz('tap'); draw(false); }));
  $('#rng').addEventListener('input', (e) => { const g = listNow()[e.target.value]; if (g && !busy) { target = g.id; want = (g.price * 100) / Math.max(1, stakeNow()); draw(false); } });
  $('#all').addEventListener('click', () => $('#pick').scrollIntoView({ behavior: calm ? 'auto' : 'smooth', block: 'center' }));
  $('#sort').addEventListener('click', () => { cheap = !cheap; draw(); });
  $('#fast').addEventListener('click', (e) => { fast = !fast; save('fast', fast ? 1 : 0); e.currentTarget.setAttribute('aria-checked', fast); toast(fast ? 'Быстрая прокрутка включена' : 'Быстрая прокрутка выключена'); });
  $('#from').addEventListener('click', () => {
    if (busy) return;
    if (!S.state.items.length) return toast('Подарков пока нет. Откройте кейс или купите на витрине');
    const d = modal(`<h2>Что улучшаем?</h2><p class="mute small">Можно выбрать несколько подарков.</p><div class="odds">${S.state.items.slice(0, 60).map((i) => giftCard(i.gift, '', `data-i="${i.id}" aria-pressed="${picked.includes(i.id)}"`, 'button')).join('')}</div><button class="btn" data-close>Готово</button><button class="btn flat" id="none">Играть на монеты</button>`);
    $$('[data-i]', d).forEach((b) => b.addEventListener('click', () => { const id = Number(b.dataset.i), on = picked.includes(id); picked = on ? picked.filter((p) => p !== id) : [...picked, id]; b.setAttribute('aria-pressed', !on); }));
    $('#none', d).addEventListener('click', () => { picked = []; d.close(); });
    d.addEventListener('close', () => { autoTarget(); draw(); });
  });
  let turns = 0;
  $('#go').addEventListener('click', () => run($('#go'), async () => {
    busy = true;
    const dial = $('#dial'), hand = $('.hand', root); dial.classList.remove('win', 'miss');
    try {
      const paid = stakeNow(), r = await call('upgrade', picked.length ? { items: picked, target } : { stake: getStake(), target });
      if (scrollY > 120) scrollTo({ top: 0, behavior: calm ? 'auto' : 'smooth' });
      // Стрелка показывает настоящий бросок: золотой сектор — это числа от 0 до шанса.
      const angle = 180 - r.chance * 180 + r.roll * 360;
      turns += 5;
      await hand.animate([{ transform: hand.style.transform || 'rotate(180deg)' }, { transform: `rotate(${turns * 360 + angle}deg)` }], { duration: calm ? 300 : fast ? 900 : 4200, easing: 'cubic-bezier(.12,.75,.12,1)', fill: 'forwards' }).finished;
      hand.style.transform = `rotate(${angle % 360}deg)`;
      if (!root.isConnected) return;
      dial.classList.add(r.win ? 'win' : 'miss'); buzz(r.win ? 'success' : 'warning');
      picked = [];
      if (r.win) prize([r], 'Улучшено', (GIFT[r.gift].price * 100) / paid); else toast(`Не повезло: выпало ${pct(r.roll)}, нужно меньше ${pct(r.chance)}`);
    } finally { busy = false; if (root.isConnected) { autoTarget(); draw(); } }
  }));
  info(root, `<h2>Как считается шанс</h2><p>Шанс = ${RTP * 100}% × ставка ÷ цена подарка. Стрелка останавливается там, куда указал раунд: золотой сектор ровно такой, как ваш шанс.</p>${rtpNote}`);
  ups(); autoTarget(); draw();
  return onState(ups);
}

/* Окно с выигранными подарками. x — во сколько раз приз дороже ставки. */
export function prize(list, head, x = null) {
  const sum = list.reduce((a, r) => a + GIFT[r.gift].price * 100, 0), ids = list.map((r) => r.item), one = list.length === 1;
  const rank = RARITY[GIFT[list[0].gift].rarity].name;
  const d = modal(`<div class="win-card">${one ? `<small>${x > 1 || x === null ? `${rank} выигрыш` : `${rank} подарок`}</small>` : ''}${x ? `<span class="mx ${x > 1 ? '' : 'mute'}">${mult(x)}</span>` : ''}<h2>${head}</h2>${one ? `<div class="pic">${art(list[0].gift)}</div><span>${title(list[0].gift)}</span>${price(sum)}` : `<div class="odds" style="width:100%">${list.map((r) => giftCard(r.gift)).join('')}</div>${price(sum)}`}</div>
    <div class="row"><a class="btn gold" href="#/game/upgrade/${ids.join(',')}">${icon('up2')}Улучшить</a><button class="btn flat" id="sell">Продать ${coins(sum)}</button></div><button class="btn" data-close>Забрать</button><p class="mute small center">Игровая копия, не настоящий подарок Telegram</p>`, { style: `--c:${color(list[0].gift)}` });
  $('#sell', d).addEventListener('click', (e) => run(e.currentTarget, async () => { const r = await call('sell', { items: ids }); d.close(); toast(`Продано за ${coins(r.sum)}`); }));
}

/* ================= Ракетка ================= */
const points = [];
export function rocket(root) {
  let raf = 0, alive = true, watching = false;
  root.innerHTML = `<div class="stage sky" id="sky">${night}${bar('Ракетка', '<div class="past" id="past"></div>').replace('<span class="grow"></span>', '')}<div class="x num" id="x">×1,00</div><div class="note" id="note" role="status"></div><div class="ship">${art('TgRocket')}${art('TgBear')}</div></div>
    <button class="btn" id="go"></button>${stakeBox()}
    <label class="stake"><span class="mute" style="flex:none">Автовывод ×</span><input id="auto" inputmode="decimal" autocomplete="off" placeholder="выключен" value="${esc(load('auto') ?? '')}"></label>${rtpNote}`;
  bindStake(root);
  $('#auto').addEventListener('input', (e) => save('auto', e.target.value));
  const past = () => { $('#past').innerHTML = points.slice(0, 7).map((p) => `<b class="${p >= 10 ? 'top10' : p >= 2 ? 'hi' : ''}">${mult(p).slice(1)}×</b>`).join(''); };
  const go = $('#go'), sky = $('#sky');
  function idle() { cancelAnimationFrame(raf); go.className = 'btn'; go.textContent = 'Сделать ставку'; go.disabled = false; $$('.stake input, .stake button', root).forEach((e) => { e.disabled = false; }); }
  function frame() {
    const a = S.state.active.rocket; if (!a || !alive) return;
    const m = Math.min(a.auto, rocketAt(serverNow() - a.start));
    $('#x').textContent = mult(m); go.textContent = `Забрать ${coins(Math.floor(a.stake * m))}`;
    raf = requestAnimationFrame(frame);
  }
  function land(r) {
    if (!alive || !r) return;
    idle(); sky.className = `stage sky ${r.payout ? '' : 'boom'}`;
    points.unshift(r.point); past();
    $('#x').textContent = mult(r.payout ? r.mult : r.point);
    $('#note').innerHTML = r.payout ? `<span class="green">+${coins(r.payout)}</span> <span class="mute">ракета улетела бы на ${mult(r.point)}</span>` : '<span class="red">Ракета улетела</span>';
    buzz(r.payout ? 'success' : 'warning');
  }
  async function fly() {
    if (watching) return; watching = true;
    go.className = 'btn gold'; go.disabled = false; sky.className = 'stage sky fly'; $('#note').textContent = '';
    $$('.stake input, .stake button', root).forEach((e) => { e.disabled = true; });
    frame();
    try { land(await watch()); } catch { if (alive) { toast('Связь прервалась, обновляем раунд'); await call('state').catch(() => {}); idle(); } } finally { watching = false; }
  }
  go.addEventListener('click', async () => {
    if (S.state.active.rocket) { go.disabled = true; try { await call('rocketCash'); } catch (e) { if (!(e instanceof Stop)) throw e; go.disabled = false; } return; }
    const auto = $('#auto').value.trim().replace(',', '.');
    run(go, async () => { await call('rocketStart', { stake: getStake(), ...(auto && { auto: Number(auto) }) }); fly(); });
  });
  info(root, `<h2>Как летит ракета</h2><p>Точка, где ракета улетит, задана до старта. Шанс долететь до ×N равен ${RTP * 100}% ÷ N: до ×2 — ${pct(RTP / 2)}, до ×10 — ${pct(RTP / 10)}. Потолок — ×${ROCKET_MAX}.</p><p>Итог считает сервер в момент, когда он получил нажатие. При медленной связи ставьте автовывод.</p>${rtpNote}`);
  past(); idle(); if (S.state.active.rocket) fly();
  return () => { alive = false; cancelAnimationFrame(raf); };
}

/* ================= Мины ================= */
export function mines(root) {
  let count = Number(load('mines')) || 3, end = null;
  root.innerHTML = `${bar('Мины')}<div class="mines" id="grid">${Array.from({ length: MINES_CELLS }, (_, i) => `<button data-c="${i}" aria-label="Клетка ${i + 1}"></button>`).join('')}</div><div class="total" id="total" role="status"></div><div class="stack"><div id="setup" class="stack">${stakeBox()}${stepper('mc', count, 'Мин на поле', bomb)}</div><button class="btn" id="go"></button></div>${rtpNote}`;
  const box = $('#setup');
  bindStake(root, () => draw());
  bindStepper($('#mc'), { min: 1, max: 24, get: () => count, set: (v) => { count = v; save('mines', v); draw(); } });
  function draw() {
    const a = S.state.active.mines, open = a?.opened ?? end?.opened ?? [];
    $$('[data-c]', root).forEach((b, i) => {
      const isMine = !a && end?.mines.includes(i), safe = open.includes(i);
      b.className = safe ? 'safe' : isMine ? `bomb ${i === end.cell ? '' : 'dim'}` : ''; b.disabled = !a || safe;
      const want = safe ? 'gem' : isMine ? 'mine' : ''; if ((b.dataset.a ?? '') !== want) { b.dataset.a = want; b.innerHTML = safe ? art('TgDiamond') : isMine ? bomb : ''; }
    });
    box.hidden = Boolean(a);
    const go = $('#go');
    if (a) {
      const next = minesMult(a.mines, a.opened.length + 1), left = MINES_CELLS - a.opened.length;
      $('#total').innerHTML = `<div>Следующая клетка: <span class="gold">${mult(next)}</span> <span class="mute">шанс ${pct((left - a.mines) / left)}</span></div>`;
      go.className = 'btn gold'; go.textContent = a.opened.length ? `Забрать ${coins(Math.floor(a.stake * a.mult))}` : 'Откройте клетку'; go.disabled = !a.opened.length;
    } else {
      $('#total').innerHTML = end ? (end.payout ? `<div><b class="green">+${coins(end.payout)}</b><br>${mult(end.mult)}</div>` : '<b class="red">Мина!</b>') : `<div class="mute">Первая клетка: ${mult(minesMult(count, 1))}, шанс ${pct((25 - count) / 25)}</div>`;
      go.className = 'btn'; go.textContent = 'Начать игру'; go.disabled = false;
    }
  }
  const act = (fn) => run(null, async () => { try { await fn(); } finally { if (root.isConnected) draw(); } });
  let wait = false;
  const once = (fn) => async () => { if (wait) return; wait = true; await act(fn); wait = false; };
  $('#go').addEventListener('click', once(async () => {
    const a = S.state.active.mines;
    if (!a) { end = null; await call('minesStart', { stake: getStake(), mines: count }); return; }
    const r = await call('minesCash'); end = { ...r, opened: a.opened }; buzz('success');
  }));
  $$('[data-c]', root).forEach((b, i) => b.addEventListener('click', once(async () => {
    const opened = S.state.active.mines.opened, r = await call('minesOpen', { cell: i }); buzz(r.boom ? 'warning' : 'tap');
    if (r.boom) end = { ...r, opened }; else if (r.payout) end = { ...r, opened: [...opened, i] };
  })));
  info(root, `<h2>Мины</h2><p>Мины расставлены до первого хода. Множитель = ${RTP * 100}% ÷ вероятность дойти до этой клетки. Забрать можно после любой удачной клетки.</p>${rtpNote}`);
  draw();
  return () => {};
}

/* ================= Мишка на дороге ================= */
const tree = `<svg viewBox="0 0 96 430" preserveAspectRatio="xMidYMin slice" aria-hidden="true"><g stroke="#8fa3c9" stroke-width="1.5"><circle cx="30" cy="96" r="30" fill="#3f8a63"/><circle cx="30" cy="94" r="21" fill="#57a77b"/><circle cx="28" cy="90" r="12" fill="#fff"/><path d="M10 340h60v44H10Z" fill="#b77845"/><path d="M10 354h60M10 369h60"/><path d="M8 336h64v7H8Z" fill="#fff"/></g></svg>`;
export function trail(root) {
  let level = load('level') in TRAIL ? load('level') : 'easy', wait = false, end = null;
  const GAP = 104, X0 = 96;
  const CARS = ['#e3313f', '#3f7bff', '#f5b62e', '#2fc28b', '#8f5bf0'];
  const car = (c) => `<svg class="car" viewBox="0 0 58 112" aria-hidden="true"><rect x="3" y="14" width="9" height="22" rx="3" fill="#1a1d2c"/><rect x="46" y="14" width="9" height="22" rx="3" fill="#1a1d2c"/><rect x="3" y="76" width="9" height="22" rx="3" fill="#1a1d2c"/><rect x="46" y="76" width="9" height="22" rx="3" fill="#1a1d2c"/><rect x="6" y="3" width="46" height="106" rx="15" fill="${c}" stroke="#1c2136" stroke-width="2"/><path d="M12 40c0-9 7-12 17-12s17 3 17 12v36c0 6-7 9-17 9s-17-3-17-9Z" fill="#fff" opacity=".22"/><path d="M13 72h32l-3 15c-8 3-18 3-26 0Z" fill="#cfe8ff"/><path d="M15 40h28l-2-9c-8-2-16-2-24 0Z" fill="#9cc3e8"/><circle cx="15" cy="103" r="4" fill="#fff6bf"/><circle cx="43" cy="103" r="4" fill="#fff6bf"/></svg>`;
  root.innerHTML = `<div class="stage road"><div class="lane" id="lane"></div>${bar('Мишка')}</div><div class="total" id="total" role="status"></div><div class="stack"><div id="setup" class="stack">${stakeBox()}${seg('lv', Object.entries(TRAIL).map(([k, v]) => [k, v.name]), level)}</div><div class="row"><button class="btn" id="go"></button><button class="btn gold" id="cash" hidden></button></div></div>${rtpNote}`;
  bindStake(root, () => draw()); bindSeg($('#lv'), (v) => { level = v; save('level', v); end = null; build(); draw(); });
  function build() {
    const lv = S.state.active.trail?.level ?? level;
    $('#lane').innerHTML = `<div class="walk">${tree}</div>${Array.from({ length: TRAIL[lv].steps }, (_, i) => `<div class="pad" style="left:${X0 + GAP * i}px;width:${GAP}px;--t:${2.6 + ((i * 7) % 5) * 0.45}s;--w:-${((i * 13) % 9) * 0.6}s">${car(CARS[(i * 3) % 5])}<span class="price"></span><div class="hole"></div><b>${mult(trailMult(lv, i + 1))}</b></div>`).join('')}<div class="hop" id="hop">${art('TgBear')}</div>`;
  }
  function draw() {
    const a = S.state.active.trail, at = a?.step ?? end?.at ?? 0, lv = a?.level ?? level;
    $$('.pad', root).forEach((p, i) => { const hit = end?.boom && i === at - 1; p.className = `pad ${i < at && !hit ? 'done' : ''} ${a && i === at ? 'next' : ''} ${hit ? 'hit' : ''}`; $('.price', p).outerHTML = price(Math.floor((a?.stake ?? getStake()) * trailMult(lv, i + 1) + 1e-6)); });
    $('#hop').style.left = `${at ? X0 + GAP * (at - 1) + 2 : -4}px`; $('#lane').style.transform = `translateX(${-Math.max(0, GAP * (at - 1) + (at > 1 ? X0 - GAP : 0))}px)`;
    $('#setup').hidden = Boolean(a); $('#go').textContent = a ? 'Идти' : 'Начать игру'; $('#cash').hidden = !a?.step;
    if (a?.step) $('#cash').textContent = `Забрать ${coins(Math.floor(a.stake * a.mult + 1e-6))}`;
    $('#total').innerHTML = !a && end ? (end.payout ? `<div><b class="green">+${coins(end.payout)}</b><br>${mult(end.mult)}</div>` : '<b class="red">Мишку сбила машина</b>') : `<div class="mute">Шанс пройти каждую полосу: ${pct(TRAIL[lv].p)}</div>`;
  }
  const act = (fn) => async () => { if (wait) return; wait = true; try { await run(null, fn); } finally { wait = false; if (root.isConnected) draw(); } };
  $('#go').addEventListener('click', act(async () => {
    if (!S.state.active.trail) { await call('trailStart', { stake: getStake(), level }); end = null; build(); return; }
    const r = await call('trailStep'); const free = r.payout ? hide(r.payout) : () => {};
    const hop = $('#hop'); hop.classList.remove('jump'); void hop.offsetWidth; hop.classList.add('jump'); buzz(r.boom ? 'warning' : 'tap');
    if (r.boom || r.payout) end = { at: r.step, ...r };
    draw(); if (r.boom) hop.classList.add('fall');
    await sleep(calm ? 0 : r.boom ? 700 : 380); free();
  }));
  $('#cash').addEventListener('click', act(async () => { const at = S.state.active.trail.step, r = await call('trailCash'); end = { at, ...r }; buzz('success'); if (r.safe > at) toast(`Можно было пройти ещё полос: ${r.safe - at}`); }));
  info(root, `<h2>Мишка</h2><p>На какой полосе проедет машина, решено до первого шага. Машины на экране — украшение, на исход они не влияют.</p><table><tr><th>Сложность</th><th>Шанс шага</th><th>Полос</th><th>Максимум</th></tr>${Object.entries(TRAIL).map(([k, v]) => `<tr><td>${v.name}</td><td>${pct(v.p)}</td><td>${v.steps}</td><td>${mult(trailMult(k, v.steps))}</td></tr>`).join('')}</table>${rtpNote}`);
  build(); draw();
  return () => {};
}

/* ================= Плинко ================= */
export function plinko(root) {
  let rows = Number(load('rows')) || 12, risk = load('risk') in RISKS ? load('risk') : 'low', alive = true, raf = 0;
  const balls = new Set();
  root.innerHTML = `<div class="stage board">${bar('Плинко')}<canvas id="cv"></canvas><div class="slots" id="slots"></div></div><div class="total" id="total" role="status"><span class="mute">Бросайте сколько угодно шариков подряд</span></div><div class="stack"><button class="btn" id="go">Бросить шарик</button>${stakeBox()}${stepper('rows', rows, 'Рядов')}${seg('risk', Object.entries(RISKS), risk)}</div>${rtpNote}`;
  const cv = $('#cv'), g = cv.getContext('2d'); let W = 0, H = 0;
  const size = () => { W = cv.clientWidth; H = Math.min(390, W * 0.88); const d = Math.min(3, devicePixelRatio || 1); cv.width = W * d; cv.height = H * d; cv.style.height = `${H}px`; g.setTransform(d, 0, 0, d, 0, 0); };
  const gap = () => (W - 16) / (rows + 1), py = (r) => 26 + ((H - 34) / rows) * r;
  function table() {
    const t = plinkoTable(rows, risk);
    $('#slots').innerHTML = t.map((m, k) => { const q = Math.abs(k - rows / 2) / (rows / 2), c = ['#8fcf7e', '#e8cf63', '#f3ae6b', '#ec7aa8', '#9a7bf0'][Math.min(4, Math.floor(q * 5))]; return `<b class="${rows > 12 ? 's' : ''}" style="background:${c}">${m >= 100 ? Math.round(m) : String(m).replace('.', ',')}</b>`; }).join('');
  }
  function draw(now) {
    g.clearRect(0, 0, W, H); g.fillStyle = '#dfe4ff';
    for (let r = 0; r < rows; r++) for (let i = 0; i < r + 3; i++) { g.beginPath(); g.arc(W / 2 + (i - (r + 2) / 2) * gap(), py(r), rows > 13 ? 2 : 2.7, 0, 7); g.fill(); }
    for (const b of balls) {
      const t = (now - b.t0) / b.ms, i = Math.min(rows, Math.floor(t)), f = Math.min(1, t - i), dir = (k) => (b.path[k] ? 0.5 : -0.5);
      let x = 0; for (let k = 0; k < Math.min(i, rows); k++) x += dir(k);
      if (i < rows) x += dir(i) * f;
      const y0 = i ? py(i - 1) - 7 : 4, y1 = i < rows ? py(i) - 7 : H, y = y0 + (y1 - y0) * f - (i ? Math.sin(f * Math.PI) * 7 : 0);
      const R = Math.min(9, gap() * 0.34), X = W / 2 + x * gap(), sh = g.createRadialGradient(X - R / 3, y - R / 3, 1, X, y, R); sh.addColorStop(0, '#fff3b8'); sh.addColorStop(1, '#ff9d1f'); g.beginPath(); g.fillStyle = sh; g.arc(X, y, R, 0, 7); g.fill();
      if (t >= rows + 0.6) { balls.delete(b); b.done(); }
    }
    if (alive && balls.size) raf = requestAnimationFrame(draw); else raf = 0;
  }
  const kick = () => { if (!raf) raf = requestAnimationFrame(draw); };
  const locked = () => { if (balls.size || pending) { toast('Дождитесь, пока шарики упадут'); return true; } return false; };
  let pending = 0;
  bindStake(root);
  bindStepper($('#rows'), { min: 8, max: 16, get: () => rows, set: (v) => { if (locked()) return; rows = v; save('rows', v); table(); kick(); } });
  $$('#rows button').forEach((b) => b.addEventListener('click', () => { $('#rows b').textContent = rows; }));
  bindSeg($('#risk'), (v) => { if (locked()) return false; risk = v; save('risk', v); table(); });
  $('#go').addEventListener('click', async () => {
    if (pending > 4 || balls.size > 14) return;
    pending++;
    try {
      const stake = getStake(), r = await call('plinko', { stake, rows, risk }), free = hide(r.payout); buzz('tap');
      if (!alive) return free();
      balls.add({ t0: performance.now(), ms: calm ? 20 : 125, path: r.path, done() {
        free(); const s = $$('#slots b')[r.slot]; s.classList.remove('hit'); void s.offsetWidth; s.classList.add('hit');
        $('#total').innerHTML = `<div><b class="${r.payout > stake ? 'green' : ''}">+${coins(r.payout)}</b><br><span class="mute">${mult(r.mult)}</span></div>`;
      } }); kick();
    } catch (e) { if (!(e instanceof Stop)) throw e; } finally { pending--; }
  });
  $('#info').addEventListener('click', () => { const p = plinkoProbs(rows), t = plinkoTable(rows, risk); modal(`<h2>Плинко: шансы</h2><p>Каждый гвоздик отклоняет шарик влево или вправо с шансом 50 %. Рядов: ${rows}, риск: ${RISKS[risk].toLowerCase()}.</p><table><tr><th>Лунки</th><th>Множитель</th><th>Шанс</th></tr>${t.slice(0, Math.floor(rows / 2) + 1).map((m, k) => `<tr><td>${k === rows - k ? `${k + 1}` : `${k + 1} и ${rows - k + 1}`}</td><td>${mult(m)}</td><td>${pct(k === rows - k ? p[k] : p[k] * 2)}</td></tr>`).join('')}</table>${rtpNote}`); });
  const onSize = () => { size(); draw(performance.now()); };
  addEventListener('resize', onSize); table(); onSize();
  return () => { alive = false; cancelAnimationFrame(raf); removeEventListener('resize', onSize); };
}

/* ================= Шторм ================= */
const CRYSTAL = [[100, 'AstralShard-260'], [25, 'AstralShard-77'], [5, 'AstralShard-140'], [0, 'AstralShard-58']];
export function storm(root) {
  const idle = Array.from({ length: 30 }, (_, i) => STORM_SYMBOLS[(i * 7 + Math.floor(i / 6) * 3) % 8].id), WAIT = [1000, 550, 220];
  let speed = Number(load('speed') ?? 0) % 3 || 0, double = false, auto = false, alive = true, spinning = false, bad = false;
  const { double: D, bonus: B } = STORM_MODES;
  root.innerHTML = `${bar('Шторм')}<div class="storm" id="grid"></div><div class="total" id="total" role="status"><span class="mute">Соберите 8 одинаковых в любых местах поля</span></div>
    <div class="bet"><button data-b="-1" aria-label="Уменьшить ставку">−</button><label>${'<input id="stake" inputmode="decimal" autocomplete="off" aria-label="Ставка в монетах">'}${icon('star')}</label><button data-b="1" aria-label="Увеличить ставку">+</button></div>
    <div class="ctl"><div class="ctl-top"><div>Скорость<div class="speed" role="group" aria-label="Скорость">${[0, 1, 2].map((v) => `<button data-s="${v}" aria-label="Скорость ${v + 1}" aria-pressed="${v === speed}"></button>`).join('')}</div></div><div>Автоспин${toggle('auto', 'Автоспин', false)}</div></div>
      <button class="spin" id="go" aria-label="Крутить">${icon('spin')}</button>
      <div class="deals"><button id="buy"><span class="two">${art('AstralShard-58')}${art('AstralShard-260')}</span>Купить грозу<span id="pb"></span><small>кристаллов в ${Math.round(B.bolt / STORM_MODES.normal.bolt)} раз больше</small></button><button id="dbl" role="switch" aria-checked="false"><span class="tog"><i></i></span>Двойной шанс<span id="pd"></span><small>кристаллов вдвое больше</small></button></div></div>
    <p class="mute small">Возврат игроку: обычная игра ${pct(STORM_MODES.normal.rtp)}, двойной шанс ${pct(D.rtp)}, гроза ${pct(B.rtp)}. Кристаллы умножают весь выигрыш, их множители складываются.</p>`;
  const grid = $('#grid'), stake = $('#stake'); stake.value = load('stake') ?? '50';
  const cost = (mode) => { const u = getStake(); return u > 0 ? price(stormCost(u, mode)) : '—'; };
  const labels = () => { $('#pb').innerHTML = cost('bonus'); $('#pd').innerHTML = `Ставка ${cost('double')}`; $('#dbl').setAttribute('aria-checked', double); $('.tog', $('#dbl')).classList.toggle('on', double); };
  const LADDER = [1, 2, 5, 10, 20, 50, 100, 200, 300, 500, 1000, 2000, 5000, 10000, 20000, 50000, 100000];
  stake.addEventListener('input', () => { save('stake', stake.value); labels(); });
  $$('[data-b]', root).forEach((b) => b.addEventListener('click', () => { const u = getStake() / 100; stake.value = (Number(b.dataset.b) > 0 ? LADDER.find((v) => v > u) : LADDER.findLast((v) => v < u)) ?? stake.value; save('stake', stake.value); labels(); buzz('tap'); }));
  $$('[data-s]', $('.speed', root)).forEach((b) => b.addEventListener('click', () => { speed = Number(b.dataset.s); save('speed', speed); $$('.speed button', root).forEach((x) => x.setAttribute('aria-pressed', x === b)); }));
  const fill = (cells, bolts = []) => { grid.style.setProperty('--sp', `${[0.45, 0.28, 0.15][speed]}s`); grid.innerHTML = cells.map((id, i) => { const b = bolts.find((v) => v.cell === i); return `<div data-s="${id}" class="${b ? 'b' : ''}" style="animation-delay:${((i % 6) * 60 + (4 - Math.floor(i / 6)) * 45) * [1, 0.5, 0.15][speed]}ms">${art(b ? CRYSTAL.find(([v]) => b.value >= v)[1] : id)}${b ? `<b>${b.value}x</b>` : ''}</div>`; }).join(''); };
  fill(idle); labels();
  const stopAuto = () => { auto = false; $('#auto')?.setAttribute('aria-checked', false); };
  async function spin(mode) {
    const u = getStake(); bad = true;
    const r = await call('storm', { stake: u, mode }), free = hide(r.payout), paid = stormCost(u, mode); bad = false;
    grid.className = 'storm'; fill(r.grid, r.bolts); void grid.offsetWidth; grid.className = 'storm drop-in'; $('#total').innerHTML = ''; buzz('tap');
    await sleep(calm ? 50 : WAIT[speed]); free(); if (!root.isConnected) return;
    if (!r.wins.length) { $('#total').innerHTML = '<span class="mute">Мимо</span>'; return; }
    for (const w of r.wins) $$(`[data-s="${w.id}"]`, grid).forEach((c) => c.classList.add('hit'));
    grid.className = 'storm shown'; buzz('success');
    $('#total').innerHTML = `<div><b class="${r.payout > paid ? 'green' : ''}">+${coins(r.payout)}</b><br><span class="mute">${r.wins.map((w) => `${GIFT[w.id].name} ${w.count} шт.`).join(', ')}${r.bolts.length ? `, кристаллы ×${r.boost}` : ''}: ${mult(r.mult)}</span></div>`;
  }
  async function play(mode) {
    if (spinning) return; spinning = true; const lock = [$('#go'), $('#buy'), $('#dbl')]; lock.forEach((b) => { b.disabled = true; });
    await run(null, async () => {
      do { await spin(mode); if (auto && alive) await sleep(calm ? 100 : WAIT[speed] + 350); } while (auto && alive && mode !== 'bonus');
    });
    if (bad) stopAuto(); spinning = false; lock.forEach((b) => { b.disabled = false; });
  }
  $('#go').addEventListener('click', () => play(double ? 'double' : 'normal'));
  $('#buy').addEventListener('click', () => {
    const d = modal(`<div class="win-card">${art('AstralShard-260', 'big')}<h2>Купить грозу?</h2><p class="mute">Один спин, где кристаллов с множителем в ${Math.round(B.bolt / STORM_MODES.normal.bolt)} раз больше. Выигрыш не гарантирован.</p>${cost('bonus')}</div><button class="btn" id="yes">Купить</button>`);
    $('#yes', d).addEventListener('click', () => { d.close(); play('bonus'); });
  });
  $('#dbl').addEventListener('click', () => { double = !double; buzz('tap'); labels(); });
  $('#auto').addEventListener('click', () => { auto = !auto; $('#auto').setAttribute('aria-checked', auto); if (auto) play(double ? 'double' : 'normal'); });
  info(root, `<h2>Шторм: выплаты</h2><p class="mute small">Множитель к ставке за одинаковые символы на поле. Шанс указан для обычной игры.</p><table><tr><th></th><th>8–9</th><th>10–11</th><th>12+</th><th>Шанс в клетке</th></tr>${[...STORM_SYMBOLS].reverse().map((s) => `<tr><td>${art(s.id)}</td>${s.pays.map((p) => `<td>${mult(p)}</td>`).join('')}<td>${pct(s.p)}</td></tr>`).join('')}<tr><td>${art('AstralShard-58')}</td><td colspan="3">Множитель от ×2 до ×500</td><td>${pct(STORM_MODES.normal.bolt)}</td></tr></table><p class="mute small">Кристаллы: двойной шанс — ${pct(D.bolt)} и цена ×${String(D.cost).replace('.', ',')}, гроза — ${pct(B.bolt)} и цена ×${String(B.cost).replace('.', ',')} от ставки. Точный возврат: ${Object.values(STORM_MODES).map((m) => `${m.name.toLowerCase()} ${pct(m.rtp)}`).join(', ')}.</p>`);
  return () => { alive = false; auto = false; };
}
