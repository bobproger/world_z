import type { WebGLRenderer } from 'three';

export interface DiagSource {
  profile: string; auto: boolean; scale: number; level: number; detail: number; objects: number; pages: string; voices: number; memoryMB: number; passes: string;
  gpu: string; software: boolean; triangles: number; extra: string;
}

/** Диагностика: обновляется раз в секунду, чтобы сама не портила замер. */
export class Diagnostics {
  readonly el = document.createElement('pre');
  fps = 0;
  frameMs = 0;
  p95 = 0;
  /** Среднее отклонение соседних кадров: ровные 33 мс приятнее, чем чередование 20 и 45. */
  jitter = 0;
  cpuMs = 0;
  private frames: number[] = [];
  private cpu = 0;
  private t = 0;
  private visible = false;

  constructor(host: HTMLElement) { this.el.className = 'diag'; this.el.hidden = true; host.append(this.el); }

  show(v: boolean): void { this.visible = v; this.el.hidden = !v; }

  /** Возвращает true раз в секунду, когда накоплен новый замер. gpu — 0, если устройство не даёт таймера. */
  frame(ms: number, cpu: number, gpu: number, r: WebGLRenderer, src: () => DiagSource): boolean {
    this.frames.push(ms); this.cpu += cpu; this.t += ms;
    if (this.t < 1000) return false;
    const n = this.frames.length, sorted = [...this.frames].sort((a, b) => a - b);
    this.frameMs = this.t / n; this.cpuMs = this.cpu / n;
    this.fps = (n * 1000) / this.t;
    this.p95 = sorted[Math.min(n - 1, Math.floor(n * 0.95))]!;
    this.jitter = this.frames.reduce((a, m, i) => a + (i ? Math.abs(m - this.frames[i - 1]!) : 0), 0) / Math.max(1, n - 1);
    this.frames.length = 0; this.t = this.cpu = 0;
    if (this.visible) {
      const s = src(), i = r.info, c = r.domElement;
      this.el.textContent = [
        `FPS ${this.fps.toFixed(1)}   кадр ${this.frameMs.toFixed(1)} мс   p95 ${this.p95.toFixed(1)}   рывки ±${this.jitter.toFixed(1)}`,
        `процессор ${this.cpuMs.toFixed(1)} мс   видеокарта ${gpu ? gpu.toFixed(1) + ' мс' : 'нет данных'}`,
        `вызовы ${i.render.calls}   треугольники ${(s.triangles / 1000).toFixed(0)}k   проходы ${s.passes}`,
        `экран ${c.width}×${c.height} (×${s.scale.toFixed(2)})   запас ${(s.level * 100).toFixed(0)}%   даль ${(s.detail * 100).toFixed(0)}%`,
        `видеопамять ≈${s.memoryMB.toFixed(0)} МБ   страницы ${s.pages}   объекты ${s.objects}   голоса ${s.voices}`,
        `профиль ${s.profile}${s.auto ? ' (авто)' : ''}   ${s.gpu}`,
        ...(s.software ? ['ВНИМАНИЕ: рисует процессор, аппаратного ускорения нет'] : []),
        s.extra,
      ].join('\n');
    }
    return true;
  }
}
