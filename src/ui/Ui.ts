import type { Settings, UserSettings } from '../core/Settings';

const h = <K extends keyof HTMLElementTagNameMap>(tag: K, cls = '', text = ''): HTMLElementTagNameMap[K] => {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (text) e.textContent = text;
  return e;
};

export class LoadingScreen {
  private el = h('div', 'load');
  private what = h('p', 'what', 'Запуск');
  private bar = h('i');
  constructor(host: HTMLElement) {
    const bar = h('div', 'bar');
    bar.append(this.bar);
    bar.setAttribute('role', 'progressbar');
    this.el.append(h('h1', '', 'Квартал после дождя'), this.what, bar);
    host.append(this.el);
  }
  set(fraction: number, what: string): void {
    this.bar.style.width = `${Math.round(fraction * 100)}%`;
    this.bar.parentElement!.setAttribute('aria-valuenow', String(Math.round(fraction * 100)));
    this.what.textContent = what;
  }
  done(): void { this.el.classList.add('done'); setTimeout(() => this.el.remove(), 900); }
}

export function showFailure(host: HTMLElement, title: string, body: string, detail = ''): void {
  host.querySelectorAll('.fail,.load').forEach((e) => e.remove());
  const el = h('div', 'fail');
  const btn = h('button', '', 'Запустить заново');
  btn.onclick = () => location.reload();
  el.append(h('h1', '', title), h('p', '', body), h('pre', '', detail), btn);
  el.setAttribute('role', 'alert');
  host.append(el);
}

/** Настройки спрятаны за одной малозаметной кнопкой. */
export class Menu {
  readonly gear = h('button', 'gear');
  private panel = h('div', 'panel');
  onOpen: ((open: boolean) => void) | null = null;
  onRespawn: (() => void) | null = null;

  constructor(host: HTMLElement, private settings: Settings) {
    this.gear.setAttribute('aria-label', 'Настройки');
    this.gear.innerHTML = '<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"><path d="M3 6h14M3 14h14"/><circle cx="7" cy="6" r="2.1" fill="#222"/><circle cx="13" cy="14" r="2.1" fill="#222"/></svg>';
    this.gear.onclick = () => this.toggle();
    this.panel.hidden = true;
    this.build();
    host.append(this.gear, this.panel);
    settings.onChange((s) => this.gear.classList.toggle('faded', s.hideControls));
    this.gear.classList.toggle('faded', settings.values.hideControls);
  }

  get open(): boolean { return !this.panel.hidden; }
  toggle(v = !this.open): void { this.panel.hidden = !v; if (v) document.exitPointerLock?.(); this.onOpen?.(v); }

  private build(): void {
    const s = this.settings;
    this.panel.append(h('h2', '', 'Настройки'));
    const sel = h('select');
    for (const [v, t] of [['auto', 'Автоматически'], ['low', 'Низкое'], ['medium', 'Среднее'], ['high', 'Высокое'], ['ultra', 'Максимальное']] as const) {
      const o = h('option', '', t); o.value = v; sel.append(o);
    }
    sel.value = s.values.profile;
    sel.onchange = () => s.set('profile', sel.value as UserSettings['profile']);
    this.row('Качество графики', sel);
    this.triangles();
    this.range('Чувствительность взгляда', 'lookSensitivity', 0.3, 2.5);
    this.range('Движение камеры при ходьбе', 'headMotion', 0, 1.5);
    this.range('Громкость', 'volume', 0, 1);
    this.check('Инвертировать вертикаль', 'invertY');
    this.check('Скрыть элементы управления', 'hideControls');
    this.check('Диагностика', 'diagnostics');
    const back = h('button', '', 'Вернуться к подъезду');
    back.onclick = () => { this.onRespawn?.(); this.toggle(false); };
    const close = h('button', '', 'Продолжить прогулку');
    close.onclick = () => this.toggle(false);
    this.panel.append(back, close, h('p', '', 'На телефоне: левая часть экрана — ходьба, правая — взгляд. Отведите палец дальше от круга, чтобы идти быстрее. На компьютере: WASD, мышь, Shift — быстрее, C — медленнее, Esc — меню.'), this.credits());
  }
  /** Лицензия CC BY требует назвать авторов; список лежит рядом с ассетами. */
  private credits(): HTMLElement {
    const d = h('details'), list = h('ul');
    d.append(h('summary', '', 'Авторы и лицензии'), h('p', '', 'Материалы и небо: ambientCG, Poly Haven, MatSynth (CC0). Модели и записи изменены: масштаб, обрезка, сжатие.'), list);
    d.ontoggle = async () => {
      if (!d.open || list.childElementCount) return;
      try {
        const all = (await (await fetch('./assets/credits.json')).json()) as Array<{ t: string; a: string; l: string; u: string }>;
        list.append(...all.map((c) => { const li = h('li', '', `«${c.t}» — ${c.a}, ${c.l}, `); li.append(h('span', '', c.u)); return li; }));
      } catch { list.append(h('li', '', 'Список не загрузился. Он есть в файле ASSETS.md проекта.')); }
    };
    return d;
  }
  private row(text: string, ctl: HTMLElement, out?: HTMLElement): void {
    const l = h('label'); l.append(h('span', '', text)); if (out) l.append(out); l.append(ctl); this.panel.append(l);
  }
  /** Крайнее правое положение — весь квартал. Число — тысячи треугольников за кадр. */
  private triangles(): void {
    const i = h('input'), out = h('output'), all = 1500, step = 50;
    i.type = 'range'; i.min = '200'; i.max = String(all + step); i.step = String(step); i.value = String(this.settings.values.triangles || all + step);
    const limit = (): number => (Number(i.value) > all ? 0 : Number(i.value));
    const show = (): void => { out.textContent = limit() ? `≈ ${limit()} тыс.` : 'всё'; };
    show();
    i.oninput = () => { this.settings.set('triangles', limit()); show(); };
    this.row('Сколько треугольников рисовать', i, out);
    this.panel.append(h('p', 'hint', 'Меньше число — меньше круг вокруг вас. Вблизи качество остаётся высоким, даль тает в дымке.'));
  }
  private range(text: string, key: 'lookSensitivity' | 'headMotion' | 'volume', min: number, max: number): void {
    const i = h('input'), out = h('output');
    i.type = 'range'; i.min = String(min); i.max = String(max); i.step = '0.05'; i.value = String(this.settings.values[key]);
    const show = (): void => { const v = Number(i.value); out.textContent = v === 0 ? 'выкл.' : `${Math.round(v * 100)}%`; };
    show();
    i.oninput = () => { this.settings.set(key, Number(i.value)); show(); };
    this.row(text, i, out);
  }
  private check(text: string, key: 'invertY' | 'hideControls' | 'diagnostics'): void {
    const i = h('input'); i.type = 'checkbox'; i.checked = this.settings.values[key];
    i.onchange = () => this.settings.set(key, i.checked);
    this.row(text, i);
  }
}
