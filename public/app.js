import { $, $$, S, avatar, balance, call, closeModals, coins, load, loadTelegram, modal, onState, refreshLive, save, showAll, startScreen, tg } from './core.js';
import * as games from './games.js';
import * as screens from './screens.js';
import { snowcap } from './scenes.js';

const app = $('#app');
let cleanup = () => {}, moves = 0;

const ROUTES = {
  '': [screens.home, 'games'], cases: [screens.cases, 'cases'], case: [screens.caseView, 'cases'], bonuses: [screens.bonuses, 'bonuses'],
  gifts: [screens.gifts, 'gifts'], fair: [screens.fair, ''], top: [screens.top, ''], rules: [screens.rules, ''],
};
const GAMES = { upgrade: games.upgrade, rocket: games.rocket, mines: games.mines, trail: games.trail, plinko: games.plinko, storm: games.storm };

function route() {
  const [name = '', a, b] = location.hash.startsWith('#/') ? location.hash.slice(2).split('/').map(decodeURIComponent) : [''];
  cleanup(); closeModals(); showAll();
  const own = (o, k) => (Object.hasOwn(o, k) ? o[k] : null);
  S.screen = name === 'game' ? a ?? '' : name.startsWith('case') ? 'cases' : '';
  const [screen, tab, param] = name === 'game' ? [own(GAMES, a) ?? screens.home, 'games', b] : [...(own(ROUTES, name) ?? ROUTES['']), a];
  // Каждый экран живёт в своём элементе: старые анимации видят, что их экран закрыт.
  const root = document.createElement('div');
  root.style.display = 'contents';
  app.replaceChildren(root);
  cleanup = screen(root, param) ?? (() => {});
  $$('.tabs a').forEach((t) => (t.dataset.tab === tab ? t.setAttribute('aria-current', 'page') : t.removeAttribute('aria-current')));
  document.body.dataset.screen = S.screen || name || 'home';
  $('#back').hidden = !name || (Object.hasOwn(ROUTES, name) && ['cases', 'bonuses', 'gifts'].includes(name));
  try { name ? tg?.BackButton.show() : tg?.BackButton.hide(); } catch { /* старый клиент */ }
  scrollTo(0, 0);
}

function chrome() {
  // В шапке — целые монеты, как на ценниках; копейки видны в подсказке.
  const b = balance();
  $('#balance').textContent = S.state ? coins(Math.floor(b / 100) * 100) : '…'; $('#balance').title = coins(b);
  document.body.classList.toggle('rich', b >= 1_000_000);
  const me = S.me?.name ?? '';
  if ($('#me').dataset.n !== me) { $('#me').dataset.n = me; $('#me').innerHTML = avatar(me); }
}

function askAge() {
  if (load('adult') === '1') return;
  const d = modal(`<img class="big" src="art/TgBear.webp" alt=""><h2 class="center">Вам есть 18 лет?</h2><p class="center">В GiftLaces играют на бесплатные монеты. Их нельзя купить или вывести, но игры похожи на азартные, поэтому вход с 18 лет.</p><button class="btn" id="yes">Да, мне есть 18</button><button class="btn flat" id="no">Нет</button>`, { locked: true });
  $('#yes', d).addEventListener('click', () => { save('adult', '1'); d.close(); });
  $('#no', d).addEventListener('click', () => { d.innerHTML = '<h2 class="center">Возвращайтесь позже</h2><p class="center">Игра доступна с 18 лет.</p>'; try { tg?.close(); } catch { /* обычный браузер */ } });
}

async function start() {
  await loadTelegram();
  const back = () => (moves ? history.back() : (location.hash = '#/'));
  $('#back').addEventListener('click', back);
  // Зимой на нижней панели лежит снег.
  if ([11, 0].includes(new Date().getMonth())) $('.tabs').insertAdjacentHTML('afterbegin', snowcap);
  try { tg?.BackButton.onClick(back); } catch { /* старый клиент */ }
  onState(chrome);
  try { await call('state'); } catch (e) {
    app.innerHTML = '<div class="card center"><h2>Не удалось войти</h2><p id="why" class="mute"></p><button class="btn" id="again">Попробовать ещё раз</button></div>';
    $('#why').textContent = e.message; $('#again').addEventListener('click', () => location.reload());
    return;
  }
  if (!location.hash.startsWith('#/')) history.replaceState(null, '', `${location.pathname}#/${startScreen}`);
  addEventListener('hashchange', () => { moves++; route(); refreshLive(); });
  route();
  askAge();
  refreshLive();
  setInterval(() => { if (!document.hidden) refreshLive(); }, 8000);
}
start();
