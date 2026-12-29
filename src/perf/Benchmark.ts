import type { App } from '../core/App';
import type { ViewDef } from '../world/types';

const WARM = 1500, LONG = 4000;
const NAMES = 6;

/**
 * Замер на самом телефоне: шесть мест квартала по четыре секунды, разрешение и подробность закреплены.
 * Итог — не «средний FPS вообще», а время кадра процессора и видеокарты в каждом месте.
 */
export class Benchmark {
  done = false;
  private el = document.createElement('div');
  private views: ViewDef[];
  private i = -1;
  private t = 0;
  private f: number[] = [];
  private cpu = 0;
  private rows: string[] = [];
  private all: number[] = [];
  private was: { enabled: boolean; level: number };

  constructor(private app: App, views: ViewDef[], host: HTMLElement) {
    // Только виды в полный рост: крупные планы для скорости не показательны.
    this.views = views.filter((v) => v.p[1] > 1.3).slice(0, NAMES);
    this.was = { enabled: app.governor.enabled, level: app.governor.level };
    app.governor.enabled = false; app.governor.level = 1; app.host.setScale(1);
    this.el.className = 'bench'; this.el.setAttribute('role', 'status'); host.append(this.el);
    this.next();
  }

  private next(): void {
    this.i++; this.t = 0; this.f = []; this.cpu = 0;
    const v = this.views[this.i];
    if (!v) return this.finish();
    const p = this.app.camera.position.clone().set(...v.p);
    this.app.freeView = { p, yaw: v.yaw, pitch: v.pitch };
    this.el.textContent = `Замер ${this.i + 1} из ${this.views.length}. Не трогайте экран.`;
  }

  frame(ms: number, cpu: number, gpu: number): void {
    if (this.done) return;
    this.t += ms;
    if (this.t < WARM) return;
    this.f.push(ms); this.cpu += cpu; this.all.push(ms);
    if (this.t < WARM + LONG) return;
    const s = [...this.f].sort((a, b) => a - b), avg = this.f.reduce((a, b) => a + b, 0) / this.f.length, r = this.app.host.gl.info.render;
    this.rows.push(`${this.views[this.i]!.name}: ${(1000 / avg).toFixed(1)} FPS, кадр ${avg.toFixed(1)}, p95 ${s[Math.floor(s.length * 0.95)]!.toFixed(1)}, проц. ${(this.cpu / this.f.length).toFixed(1)}, видео ${gpu ? gpu.toFixed(1) : '—'} мс, вызовов ${r.calls}, ${(this.app.world.triangles / 1000).toFixed(0)}k`);
    this.next();
  }

  private finish(): void {
    const a = this.app, c = a.host.gl.domElement, s = [...this.all].sort((x, y) => x - y), avg = this.all.reduce((x, y) => x + y, 0) / Math.max(1, this.all.length);
    const text = [`Квартал после дождя 3.0, замер`, `${a.gpu.name}${a.gpu.software ? ' — БЕЗ АППАРАТНОГО УСКОРЕНИЯ' : ''}`, `профиль ${a.quality.name}, ${c.width}×${c.height}, память ≈${(a.world.memory / 1048576).toFixed(0)} МБ`,
      `в среднем ${(1000 / avg).toFixed(1)} FPS, p95 ${s[Math.floor(s.length * 0.95)]?.toFixed(1)} мс`, ...this.rows].join('\n');
    const pre = document.createElement('pre'), copy = document.createElement('button'), close = document.createElement('button');
    pre.textContent = text; copy.textContent = 'Скопировать'; close.textContent = 'Закрыть';
    copy.onclick = () => { void navigator.clipboard?.writeText(text).then(() => { copy.textContent = 'Скопировано'; }, () => { copy.textContent = 'Не вышло: сделайте снимок экрана'; }); };
    close.onclick = () => this.el.remove();
    this.el.replaceChildren(pre, copy, close);
    a.freeView = null; a.governor.enabled = this.was.enabled; a.governor.level = this.was.level;
    this.done = true;
  }
}
