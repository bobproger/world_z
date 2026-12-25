// Связь с сервером, состояние, общие элементы интерфейса.
import { GIFT, RARITY } from './catalog.js';

export const $ = (sel, el = document) => el.querySelector(sel);
export const $$ = (sel, el = document) => [...el.querySelectorAll(sel)];
export const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);
export const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
export const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;

const nf = new Intl.NumberFormat('ru-RU', { maximumFractionDigits: 2 });
const mf = new Intl.NumberFormat('ru-RU', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
export const coins = (units) => nf.format(units / 100);
export const mult = (x) => `×${mf.format(Math.floor(x * 100 + 1e-7) / 100)}`;
export const pct = (p) => `${new Intl.NumberFormat('ru-RU', p >= 0.1 ? { maximumFractionDigits: 1 } : { maximumSignificantDigits: 2, maximumFractionDigits: 6 }).format(p * 100)} %`;
export const plural = (n, one, few, many) => { const a = n % 100, b = n % 10; return a > 10 && a < 20 ? many : b === 1 ? one : b > 1 && b < 5 ? few : many; };
export const icon = (id, cls = '') => `<svg class="i ${cls}" aria-hidden="true"><use href="#i-${id}"/></svg>`;
export const price = (units) => `<span class="price">${coins(units)}${icon('star')}</span>`;
export const art = (id, cls = '') => `<img src="art/${id}.webp" alt="" loading="lazy"${cls && ` class="${cls}"`}>`;
export const color = (id) => RARITY[GIFT[id].rarity].color;
export const title = (id) => (GIFT[id].model ? `${GIFT[id].name} · ${GIFT[id].model}` : GIFT[id].name);
// extra — подпись в углу карточки, например шанс.
export const giftCard = (id, extra = '', attrs = '', tag = 'div') => `<${tag} class="gift" style="--c:${color(id)}" ${attrs}>${extra && `<em>${extra}</em>`}${art(id)}<span>${title(id)}</span>${price(GIFT[id].price * 100)}</${tag}>`;
const AV = ['#5b7cff', '#ff6b6b', '#ffa94d', '#7a5cf0', '#2fc28b', '#e35fc0'];
export const avatar = (name) => { const n = String(name ?? '').trim() || '?'; return `<i class="av" style="--c:${AV[[...n].reduce((a, c) => a + c.codePointAt(0), 0) % AV.length]}">${esc([...n][0].toUpperCase())}</i>`; };

/* ---------- Хранилище браузера (может быть недоступно) ---------- */
const memory = {};
export const save = (k, v) => { memory[k] = String(v); try { localStorage.setItem(`gl_${k}`, v); } catch { /* приватный режим */ } };
export const load = (k) => { try { return localStorage.getItem(`gl_${k}`) ?? memory[k] ?? null; } catch { return memory[k] ?? null; } };

/* ---------- Вход ---------- */
const launch = new URLSearchParams(location.hash.slice(1)).get('tgWebAppData');
const query = new URLSearchParams(location.search);
export let tg = null;
export const inTelegram = Boolean(launch) || (() => { try { return Boolean(sessionStorage.getItem('gl_tma')); } catch { return false; } })();
if (launch) { try { sessionStorage.setItem('gl_tma', launch); } catch { /* только на этот запуск */ } }
const initData = launch ?? (inTelegram ? sessionStorage.getItem('gl_tma') : null);
function guestKey() {
  let k = load('guest');
  if (!/^[0-9a-f]{32}$/.test(k ?? '')) { k = Array.from(crypto.getRandomValues(new Uint8Array(16)), (b) => b.toString(16).padStart(2, '0')).join(''); save('guest', k); }
  return k;
}
const headers = { authorization: initData ? `tma ${initData}` : `guest ${guestKey()}` };
if (/^ref_[a-z0-9]+$/.test(query.get('ref') ?? '')) headers['x-ref'] = query.get('ref');
export const startScreen = /^[a-z]+$/.test(query.get('go') ?? '') ? query.get('go') : '';

export async function loadTelegram() {
  if (!inTelegram) return;
  await new Promise((done) => {
    const s = document.createElement('script');
    s.src = 'https://telegram.org/js/telegram-web-app.js';
    s.onload = s.onerror = done; setTimeout(done, 3000);
    document.head.append(s);
  });
  tg = window.Telegram?.WebApp ?? null;
  try { tg?.ready(); tg?.expand(); tg?.setHeaderColor('#191d2e'); tg?.setBackgroundColor('#191d2e'); tg?.disableVerticalSwipes?.(); } catch { /* старый клиент */ }
}
export const buzz = (kind) => { try { kind === 'tap' ? tg?.HapticFeedback.impactOccurred('light') : tg?.HapticFeedback.notificationOccurred(kind); } catch { /* нет вибрации */ } };

/* ---------- Состояние ---------- */
export const S = { state: null, me: null, live: { feed: [], top: [], online: 0, games: {} }, skew: 0, screen: '' };
const subs = new Set();
const hidden = new Set();
export const onState = (fn) => { subs.add(fn); return () => subs.delete(fn); };
export const emit = () => { for (const f of subs) f(); };
// Прячет выигрыш из баланса, пока идёт анимация, чтобы не выдать итог заранее.
export function hide(units) {
  const h = { units }; hidden.add(h); emit();
  return () => { if (hidden.delete(h)) emit(); };
}
export const showAll = () => { hidden.clear(); emit(); };
export const balance = () => (S.state ? S.state.balance - [...hidden].reduce((a, h) => a + h.units, 0) : 0);

export class Stop extends Error {}
async function request(path, body) {
  const t0 = Date.now();
  let r;
  try {
    const res = await fetch(path, { method: body ? 'POST' : 'GET', headers, body: body && JSON.stringify(body) });
    r = await res.json();
  } catch { r = { ok: false, error: 'Нет связи с сервером. Попробуйте ещё раз' }; }
  if (r.state) {
    // Ответы могут прийти не по порядку: старое состояние не должно затирать новое.
    if (!S.state || r.state.now >= S.state.now) { S.state = r.state; if (path !== '/api/watch') S.skew = r.state.now - (t0 + Date.now()) / 2; }
    if (r.me) S.me = r.me;
  }
  return r;
}
export async function call(name, args = {}) {
  const r = await request('/api/call', { name, args });
  emit();
  if (!r.ok) { toast(r.error ?? 'Что-то пошло не так'); buzz('error'); throw new Stop(r.error); }
  return r.result;
}
export async function watch() { const r = await request('/api/watch', {}); emit(); if (!r.ok) throw new Stop(r.error); return r.result; }
export async function refreshLive() { const r = await request(`/api/live${S.screen && `?g=${S.screen}`}`); if (r.feed) { S.live = r; emit(); } }
export const serverNow = () => Date.now() + S.skew;

// Запускает действие по нажатию: пока оно идёт, кнопка заблокирована; ожидаемые ошибки уже показаны.
export async function run(btn, fn) {
  if (btn?.disabled) return;
  if (btn) btn.disabled = true;
  try { await fn(); } catch (e) { if (!(e instanceof Stop)) { console.error(e); toast('Что-то пошло не так'); } } finally { if (btn) btn.disabled = false; }
}

/* ---------- Элементы ---------- */
export function toast(text) {
  const d = document.createElement('div'); d.textContent = text; $('#toasts').append(d); setTimeout(() => d.remove(), 2800);
}
export function modal(html, { locked = false, style = '' } = {}) {
  const d = document.createElement('dialog');
  d.style.cssText = style;
  d.innerHTML = (locked ? '' : `<button class="x-btn" data-close aria-label="Закрыть">${icon('x')}</button>`) + html;
  document.body.append(d);
  d.addEventListener('click', (e) => { if (!locked && (e.target === d || e.target.closest('[data-close]'))) d.close(); });
  d.addEventListener('cancel', (e) => { if (locked) e.preventDefault(); });
  d.addEventListener('close', () => d.remove());
  d.showModal();
  return d;
}
export const closeModals = () => $$('dialog').forEach((d) => d.close());

export const stakeBox = () => `<div class="stake">${icon('star')}<input id="stake" inputmode="decimal" autocomplete="off" aria-label="Ставка в монетах" value="${esc(load('stake') ?? '50')}"><button data-q="half">½</button><button data-q="double">2×</button><button data-q="max">МАКС</button></div>`;
export const getStake = () => { const v = Number($('#stake').value.replace(/\s/g, '').replace(',', '.')); return Number.isFinite(v) ? Math.round(v * 100) : 0; };
export function bindStake(root, onChange = () => {}) {
  const inp = $('#stake', root);
  const set = (u) => { inp.value = String(Math.max(1, Math.min(100000, Math.floor(u) / 100))); done(); };
  const done = () => { save('stake', inp.value); onChange(); };
  inp.addEventListener('input', done);
  $$('[data-q]', root).forEach((b) => b.addEventListener('click', () => { buzz('tap'); set({ half: getStake() / 2, double: getStake() * 2, max: balance() }[b.dataset.q]); }));
}
export const stepper = (id, value, label, pic = '') => `<div class="step" id="${id}"><button data-d="-1" aria-label="Меньше: ${label}">−</button><span>${pic || `<small>${label}</small>`}<b>${value}</b></span><button data-d="1" aria-label="Больше: ${label}">+</button></div>`;
export function bindStepper(el, { min, max, get, set }) {
  $$('button', el).forEach((b) => b.addEventListener('click', () => { const v = Math.min(max, Math.max(min, get() + Number(b.dataset.d))); set(v); $('b', el).textContent = v; buzz('tap'); }));
}
export const seg = (id, options, value) => `<div class="seg" id="${id}" role="group">${options.map(([k, n]) => `<button data-v="${k}" aria-pressed="${k === value}">${n}</button>`).join('')}</div>`;
export function bindSeg(el, fn) {
  $$('button', el).forEach((b) => b.addEventListener('click', () => { if (fn(b.dataset.v) === false) return; $$('button', el).forEach((x) => x.setAttribute('aria-pressed', x === b)); buzz('tap'); }));
}
// Верхняя строка игры: слева — свои кнопки, справа — проверка честности и шансы.
export const bar = (name, left = '') => `<h1 class="hid">${name}</h1><div class="bar">${left}<span class="grow"></span><a class="ib" href="#/fair" aria-label="Честная игра">${icon('shield')}</a><button class="ib" id="info" aria-label="Правила и шансы">${icon('help')}</button></div>`;
export const toggle = (id, label, on) => `<button class="tog" id="${id}" role="switch" aria-checked="${on}" aria-label="${label}"><i></i></button>`;
