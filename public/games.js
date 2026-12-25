// Экраны игр. Каждая функция рисует экран в root и возвращает функцию очистки.
import {
  MINES_CELLS, RISKS, ROCKET_MAX, RTP, STORM_SYMBOLS, TRAIL, UPGRADE_MIN,
  minesMult, plinkoProbs, plinkoTable, rocketAt, stormRtp, trailMult, upgradeChance,
} from './engine.js';
import { GIFT, GIFTS } from './catalog.js';
import {
  $, $$, S, Stop, art, balance, bindSeg, bindStake, bindStepper, buzz, call, calm, coins, color, esc, getStake, giftCard,
  header, hide, load, modal, mult, onState, pct, price, run, save, seg, serverNow, sleep, stakeBox, stepper, toast, watch,
} from './core.js';

const rtpNote = `<p class="mute small">Возврат игроку: ${pct(RTP)}. Из каждых 100 поставленных монет в среднем возвращается ${RTP * 100}.</p>`;
const info = (root, html) => $('#info', root).addEventListener('click', () => modal(html));

/* ================= Апгрейд ================= */
export function upgrade(root, param) {
  let picked = (param ? param.split(',').map(Number) : []).filter((id) => S.state.items.some((i) => i.id === id));
  let target = null, x = 2, busy = false;
  const usable = () => S.state.items.filter((i) => picked.includes(i.id));
  const stakeNow = () => (picked.length ? usable().reduce((a, i) => a + GIFT[i.gift].price * 100, 0) : getStake());
  const valid = (g, st) => g.price * 100 >= st * UPGRADE_MIN;

  root.innerHTML = `${header('Апгрейд', true)}
    <div class="dial" id="dial"><div class="ticks"></div><div class="arc"></div><img id="aim" alt=""><div class="hand"></div></div>
    <div class="row" style="justify-content:center"><span class="mute">Шанс улучшения</span><span class="chance num" id="chance"></span></div>
    <div class="pair"><button class="slot" id="from"></button><div class="slot to" id="to"></div></div>
    <div id="cash">${stakeBox()}</div>
    <div class="row">${[2, 4, 8, 20].map((v) => `<button class="chip" data-x="${v}" aria-pressed="${v === x}">×${v}</button>`).join('')}</div>
    <button class="btn gold" id="go">Улучшить</button>
    <div class="scroll" id="targets" aria-label="Цели"></div>`;

  const autoTarget = () => { const st = stakeNow(), list = GIFTS.filter((g) => valid(g, st)); target = list.length ? list.reduce((a, b) => (Math.abs(b.price * 100 - st * x) < Math.abs(a.price * 100 - st * x) ? b : a)).id : null; };
  function draw(keepList) {
    const st = stakeNow(), list = GIFTS.filter((g) => valid(g, st));
    if (target && !valid(GIFT[target], st)) autoTarget();
    const ch = target && st >= 100 ? upgradeChance(st, GIFT[target].price * 100) : 0;
    $('#chance').textContent = pct(ch);
    const half = ch * 180;
    $('.arc', root).style.background = `conic-gradient(from ${180 - half}deg, var(--gold) 0 ${half * 2}deg, #3a4168 ${half * 2}deg 360deg)`;
    $('#aim').src = `/art/${target ?? 'giftbox'}.webp`;
    const mine = usable();
    $('#from').innerHTML = mine.length ? `${art(mine[0].gift)}<span>Ваши подарки<b>${mine.length > 1 ? `${mine.length} шт.` : GIFT[mine[0].gift].name}</b>${price(st)}</span>` : `${art('coin')}<span>Ставка<b>Монеты</b><span class="link">Выбрать подарок</span></span>`;
    $('#to').innerHTML = target ? `${art(target)}<span>Хочу получить<b>${GIFT[target].name}</b>${price(GIFT[target].price * 100)}</span>` : '<span>Дороже подарка нет</span>';
    $('#cash').hidden = mine.length > 0;
    if (!keepList) {
      $('#targets').innerHTML = list.map((g) => giftCard(g.id, `<em>${pct(Math.min(1, upgradeChance(Math.max(st, 100), g.price * 100)))}</em>`, `data-t="${g.id}"`, 'button')).join('');
      $$('[data-t]', root).forEach((b) => b.addEventListener('click', () => { if (busy) return; target = b.dataset.t; $$('[data-x]', root).forEach((c) => c.setAttribute('aria-pressed', false)); draw(true); }));
    }
    $$('[data-t]', root).forEach((b) => { const on = b.dataset.t === target; b.setAttribute('aria-pressed', on); if (on && !keepList) $('#targets').scrollLeft = b.offsetLeft - $('#targets').offsetLeft - 120; });
    $('#go').disabled = busy || !target || st < 100;
  }
  bindStake(root, () => { autoTarget(); draw(); });
  $$('[data-x]', root).forEach((b) => b.addEventListener('click', () => { if (busy) return; x = Number(b.dataset.x); $$('[data-x]', root).forEach((c) => c.setAttribute('aria-pressed', c === b)); autoTarget(); draw(); }));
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
      const r = await call('upgrade', picked.length ? { items: picked, target } : { stake: getStake(), target });
      // Стрелка показывает настоящий бросок: золотой сектор — это числа от 0 до шанса.
      const angle = 180 - r.chance * 180 + r.roll * 360;
      turns += 5;
      await hand.animate([{ transform: hand.style.transform || 'rotate(180deg)' }, { transform: `rotate(${turns * 360 + angle}deg)` }], { duration: calm ? 300 : 4200, easing: 'cubic-bezier(.12,.75,.12,1)', fill: 'forwards' }).finished;
      hand.style.transform = `rotate(${angle % 360}deg)`;
      if (!root.isConnected) return;
      dial.classList.add(r.win ? 'win' : 'miss'); buzz(r.win ? 'success' : 'warning');
      picked = [];
      if (r.win) prize([r], 'Улучшено!'); else toast(`Не повезло: выпало ${pct(r.roll)}, нужно меньше ${pct(r.chance)}`);
    } finally { busy = false; if (root.isConnected) { autoTarget(); draw(); } }
  }));
  info(root, `<h2>Как считается шанс</h2><p>Шанс = ${RTP * 100}% × ставка ÷ цена подарка. Стрелка останавливается там, куда указал раунд: золотой сектор ровно такой, как ваш шанс.</p>${rtpNote}`);
  autoTarget(); draw();
  return () => {};
}

/* Окно с выигранными подарками */
export function prize(list, title) {
  const sum = list.reduce((a, r) => a + GIFT[r.gift].price * 100, 0), ids = list.map((r) => r.item);
  const d = modal(`<h2 class="center">${title}</h2>${list.length === 1 ? `${art(list[0].gift, 'big')}<div class="center"><h3>${GIFT[list[0].gift].name}</h3>${price(sum)}</div>` : `<div class="odds">${list.map((r) => giftCard(r.gift)).join('')}</div><p class="center">Всего ${price(sum)}</p>`}
    <div class="row"><a class="btn gold" href="#/game/upgrade/${ids.join(',')}">Улучшить</a><button class="btn flat" id="sell">Продать ${coins(sum)}</button></div><button class="btn" data-close>Оставить себе</button>`, { style: `--c:${color(list[0].gift)}` });
  $('#sell', d).addEventListener('click', (e) => run(e.currentTarget, async () => { const r = await call('sell', { items: ids }); d.close(); toast(`Продано за ${coins(r.sum)}`); }));
}

/* ================= Комета ================= */
const points = [];
export function rocket(root) {
  let raf = 0, alive = true, watching = false;
  root.innerHTML = `${header('Комета', true)}
    <div class="sky" id="sky"><div class="past" id="past"></div><div class="stars"></div><div class="x num" id="x">×1,00</div><div class="note" id="note" role="status"></div>${art('flyer')}</div>
    <button class="btn" id="go"></button>${stakeBox()}
    <label class="stake"><span class="mute" style="flex:none">Автовывод ×</span><input id="auto" inputmode="decimal" autocomplete="off" placeholder="выключен" value="${esc(load('auto') ?? '')}"></label>${rtpNote}`;
  bindStake(root);
  $('#auto').addEventListener('input', (e) => save('auto', e.target.value));
  const past = () => { $('#past').innerHTML = points.slice(0, 7).map((p) => `<b class="${p >= 2 ? 'hi' : ''}">${mult(p)}</b>`).join(''); };
  const go = $('#go'), sky = $('#sky');
  function idle() { cancelAnimationFrame(raf); go.className = 'btn'; go.textContent = 'Запустить комету'; go.disabled = false; $$('.stake input, .stake button', root).forEach((e) => { e.disabled = false; }); }
  function frame() {
    const a = S.state.active.rocket; if (!a || !alive) return;
    const m = Math.min(a.auto, rocketAt(serverNow() - a.start));
    $('#x').textContent = mult(m); go.textContent = `Забрать ${coins(Math.floor(a.stake * m))}`;
    raf = requestAnimationFrame(frame);
  }
  function land(r) {
    if (!alive || !r) return;
    idle(); sky.className = r.payout ? 'sky' : 'sky boom';
    points.unshift(r.point); past();
    $('#x').textContent = mult(r.payout ? r.mult : r.point);
    $('#note').innerHTML = r.payout ? `<span class="green">+${coins(r.payout)}</span> <span class="mute">комета улетела бы на ${mult(r.point)}</span>` : '<span class="red">Комета улетела</span>';
    buzz(r.payout ? 'success' : 'warning');
  }
  async function fly() {
    if (watching) return; watching = true;
    go.className = 'btn gold'; go.disabled = false; sky.className = 'sky fly'; $('#note').textContent = '';
    $$('.stake input, .stake button', root).forEach((e) => { e.disabled = true; });
    frame();
    try { land(await watch()); } catch { if (alive) { toast('Связь прервалась, обновляем раунд'); await call('state').catch(() => {}); idle(); } } finally { watching = false; }
  }
  go.addEventListener('click', async () => {
    if (S.state.active.rocket) { go.disabled = true; try { await call('rocketCash'); } catch (e) { if (!(e instanceof Stop)) throw e; go.disabled = false; } return; }
    const auto = $('#auto').value.trim().replace(',', '.');
    run(go, async () => { await call('rocketStart', { stake: getStake(), ...(auto && { auto: Number(auto) }) }); fly(); });
  });
  info(root, `<h2>Как летит комета</h2><p>Точка, где комета улетит, задана до старта. Шанс долететь до ×N равен ${RTP * 100}% ÷ N: до ×2 — ${pct(RTP / 2)}, до ×10 — ${pct(RTP / 10)}. Потолок — ×${ROCKET_MAX}.</p><p>Итог считает сервер в момент, когда он получил нажатие. При медленной связи ставьте автовывод.</p>${rtpNote}`);
  past(); idle(); if (S.state.active.rocket) fly();
  return () => { alive = false; cancelAnimationFrame(raf); };
}

/* ================= Мины ================= */
export function mines(root) {
  let count = Number(load('mines')) || 3, end = null;
  root.innerHTML = `${header('Мины', true)}<div class="mines" id="grid">${Array.from({ length: MINES_CELLS }, (_, i) => `<button data-c="${i}" aria-label="Клетка ${i + 1}"></button>`).join('')}</div><div class="total" id="total" role="status"></div><button class="btn" id="go"></button><div id="setup" class="stack">${stakeBox()}${stepper('mc', count, 'Мин на поле')}</div>${rtpNote}`;
  const box = $('#setup');
  bindStake(root, () => draw());
  bindStepper($('#mc'), { min: 1, max: 24, get: () => count, set: (v) => { count = v; save('mines', v); draw(); } });
  function draw() {
    const a = S.state.active.mines, open = a?.opened ?? end?.opened ?? [];
    $$('[data-c]', root).forEach((b, i) => {
      const bomb = !a && end?.mines.includes(i), safe = open.includes(i);
      b.className = safe ? 'safe' : bomb ? `bomb ${i === end.cell ? '' : 'dim'}` : ''; b.disabled = !a || safe;
      const want = safe ? 'crystal' : bomb ? 'mine' : ''; if ((b.dataset.a ?? '') !== want) { b.dataset.a = want; b.innerHTML = want && art(want); }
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

/* ================= Тропа ================= */
export function trail(root) {
  let level = load('level') in TRAIL ? load('level') : 'easy', wait = false, end = null;
  const GAP = 104, X0 = 14;
  root.innerHTML = `${header('Тропа', true)}<div class="trail"><div class="moon"></div><div class="lane" id="lane"></div></div><div class="total" id="total" role="status"></div><div class="row"><button class="btn" id="go"></button><button class="btn gold" id="cash" hidden></button></div><div id="setup" class="stack">${stakeBox()}${seg('lv', Object.entries(TRAIL).map(([k, v]) => [k, v.name]), level)}</div>${rtpNote}`;
  bindStake(root); bindSeg($('#lv'), (v) => { level = v; save('level', v); end = null; build(); draw(); });
  function build() {
    const lv = S.state.active.trail?.level ?? level;
    $('#lane').innerHTML = `<div class="bank"></div>${Array.from({ length: TRAIL[lv].steps }, (_, i) => `<div class="pad" style="left:${X0 + GAP * (i + 1)}px"><b>${mult(trailMult(lv, i + 1))}</b></div>`).join('')}<div class="hop" id="hop">${art('runner')}</div>`;
  }
  function draw() {
    const a = S.state.active.trail, at = a?.step ?? end?.at ?? 0, lv = a?.level ?? level;
    $$('.pad', root).forEach((p, i) => { p.className = `pad ${i < at && !(end?.boom && i === at - 1) ? 'done' : ''} ${a && i === at ? 'next' : ''} ${end?.boom && i === at - 1 ? 'fell' : ''}`; });
    $('#hop').style.left = `${X0 - 5 + GAP * at}px`; $('#lane').style.transform = `translateX(${-Math.max(0, GAP * (at - 1))}px)`;
    $('#setup').hidden = Boolean(a); $('#go').textContent = a ? 'Прыгнуть' : 'Начать игру'; $('#cash').hidden = !a?.step;
    if (a?.step) $('#cash').textContent = `Забрать ${coins(Math.floor(a.stake * a.mult + 1e-6))}`;
    $('#total').innerHTML = !a && end ? (end.payout ? `<div><b class="green">+${coins(end.payout)}</b><br>${mult(end.mult)}</div>` : '<b class="red">Камень ушёл под воду</b>') : `<div class="mute">Шанс каждого прыжка: ${pct(TRAIL[lv].p)}</div>`;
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
  $('#cash').addEventListener('click', act(async () => { const at = S.state.active.trail.step, r = await call('trailCash'); end = { at, ...r }; buzz('success'); if (r.safe > at) toast(`Можно было пройти ещё ${r.safe - at}`); }));
  info(root, `<h2>Тропа</h2><p>Какой камень уйдёт под воду, решено до первого прыжка.</p><table><tr><th>Сложность</th><th>Шанс прыжка</th><th>Камней</th><th>Максимум</th></tr>${Object.entries(TRAIL).map(([k, v]) => `<tr><td>${v.name}</td><td>${pct(v.p)}</td><td>${v.steps}</td><td>${mult(trailMult(k, v.steps))}</td></tr>`).join('')}</table>${rtpNote}`);
  build(); draw();
  return () => {};
}

/* ================= Плинко ================= */
export function plinko(root) {
  let rows = Number(load('rows')) || 12, risk = load('risk') in RISKS ? load('risk') : 'low', alive = true, raf = 0;
  const balls = new Set();
  root.innerHTML = `${header('Плинко', true)}<div class="board"><canvas id="cv"></canvas><div class="slots" id="slots"></div></div><div class="total" id="total" role="status"><span class="mute">Бросайте сколько угодно шариков подряд</span></div><button class="btn" id="go">Бросить шарик</button>${stakeBox()}${stepper('rows', rows, 'Рядов')}${seg('risk', Object.entries(RISKS), risk)}${rtpNote}`;
  const cv = $('#cv'), g = cv.getContext('2d'); let W = 0, H = 0;
  const size = () => { W = cv.clientWidth; H = Math.min(330, W * 0.82); const d = Math.min(3, devicePixelRatio || 1); cv.width = W * d; cv.height = H * d; cv.style.height = `${H}px`; g.setTransform(d, 0, 0, d, 0, 0); };
  const gap = () => (W - 8) / (rows + 1), py = (r) => 26 + ((H - 34) / rows) * r;
  function table() {
    const t = plinkoTable(rows, risk);
    $('#slots').style.padding = '0 4px 8px';
    $('#slots').innerHTML = t.map((m, k) => { const q = Math.abs(k - rows / 2) / (rows / 2); return `<b style="background:hsl(${150 - q * 190} 78% ${70 - q * 4}%)">${m >= 100 ? Math.round(m) : String(m).replace('.', ',')}</b>`; }).join('');
  }
  function draw(now) {
    g.clearRect(0, 0, W, H); g.fillStyle = '#dfe4ff';
    for (let r = 0; r < rows; r++) for (let i = 0; i < r + 3; i++) { g.beginPath(); g.arc(W / 2 + (i - (r + 2) / 2) * gap(), py(r), rows > 13 ? 2 : 2.7, 0, 7); g.fill(); }
    for (const b of balls) {
      const t = (now - b.t0) / b.ms, i = Math.min(rows, Math.floor(t)), f = Math.min(1, t - i), dir = (k) => (b.path[k] ? 0.5 : -0.5);
      let x = 0; for (let k = 0; k < Math.min(i, rows); k++) x += dir(k);
      if (i < rows) x += dir(i) * f;
      const y0 = i ? py(i - 1) - 7 : 4, y1 = i < rows ? py(i) - 7 : H, y = y0 + (y1 - y0) * f - (i ? Math.sin(f * Math.PI) * 7 : 0);
      g.beginPath(); g.fillStyle = '#ffc93d'; g.arc(W / 2 + x * gap(), y, Math.min(8, gap() * 0.32), 0, 7); g.fill();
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

/* ================= Вихрь ================= */
export function storm(root) {
  const idle = Array.from({ length: 30 }, (_, i) => STORM_SYMBOLS[(i * 7 + Math.floor(i / 6) * 3) % 8].id);
  root.innerHTML = `${header('Вихрь', true)}<div class="storm" id="grid"></div><div class="total" id="total" role="status"><span class="mute">Соберите 8 одинаковых в любых местах поля</span></div><button class="btn" id="go">Крутить</button>${stakeBox()}<p class="mute small">Возврат игроку: ${pct(stormRtp(STORM_SYMBOLS))}. Молнии умножают весь выигрыш, их множители складываются.</p>`;
  const grid = $('#grid');
  const fill = (cells, bolts = []) => { grid.innerHTML = cells.map((id, i) => { const b = bolts.find((v) => v.cell === i); return `<div data-s="${id}" class="${b ? 'b' : ''}" style="animation-delay:${(i % 6) * 60 + (4 - Math.floor(i / 6)) * 45}ms">${art(id)}${b ? `<b>×${b.value}</b>` : ''}</div>`; }).join(''); };
  bindStake(root); fill(idle);
  $('#go').addEventListener('click', (e) => run(e.currentTarget, async () => {
    const stake = getStake(), r = await call('storm', { stake }), free = hide(r.payout);
    grid.className = 'storm'; fill(r.grid, r.bolts); void grid.offsetWidth; grid.className = 'storm drop-in'; $('#total').innerHTML = ''; buzz('tap');
    await sleep(calm ? 50 : 1000); free(); if (!root.isConnected) return;
    if (!r.wins.length) { $('#total').innerHTML = '<span class="mute">Мимо</span>'; return; }
    for (const w of r.wins) $$(`[data-s="${w.id}"]`, grid).forEach((c) => c.classList.add('hit'));
    grid.className = 'storm shown'; buzz('success');
    $('#total').innerHTML = `<div><b class="${r.payout > stake ? 'green' : ''}">+${coins(r.payout)}</b><br><span class="mute">${r.wins.map((w) => `${GIFT[w.id].name} ${w.count} шт.`).join(', ')}${r.bolts.length ? `, молнии ×${r.boost}` : ''}: ${mult(r.mult)}</span></div>`;
  }));
  info(root, `<h2>Вихрь: выплаты</h2><p class="mute small">Множитель к ставке за одинаковые символы на поле.</p><table><tr><th></th><th>8–9</th><th>10–11</th><th>12+</th><th>Шанс в клетке</th></tr>${[...STORM_SYMBOLS].reverse().map((s) => `<tr><td>${art(s.id)}</td>${s.pays.map((p) => `<td>${mult(p)}</td>`).join('')}<td>${pct(s.p)}</td></tr>`).join('')}<tr><td>${art('bolt')}</td><td colspan="3">Множитель от ×2 до ×500</td><td>${pct(0.02)}</td></tr></table><p class="mute small">Точный расчётный возврат: ${pct(stormRtp(STORM_SYMBOLS))}.</p>`);
  return () => {};
}
