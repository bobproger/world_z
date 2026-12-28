import type { WebGLRenderer } from 'three';

export interface DiagSource { profile: string; auto: boolean; scale: number; objects: number; cells: string; voices: number; memoryMB: number; extra: string }

/** Диагностика: обновляется 4 раза в секунду, чтобы сама не портила замер. */
export class Diagnostics {
  readonly el = document.createElement('pre');
  fps = 0;
  frameMs = 0;
  p95 = 0;
  private frames: number[] = [];
  private t = 0;
  private visible = false;

  constructor(host: HTMLElement) { this.el.className = 'diag'; this.el.hidden = true; host.append(this.el); }

  show(v: boolean): void { this.visible = v; this.el.hidden = !v; }

  /** Возвращает true раз в секунду, когда накоплен новый замер. */
  frame(ms: number, r: WebGLRenderer, src: () => DiagSource): boolean {
    this.frames.push(ms);
    this.t += ms;
    if (this.t < 1000) return false;
    const n = this.frames.length;
    const sorted = [...this.frames].sort((a, b) => a - b);
    this.frameMs = this.t / n;
    this.fps = (n * 1000) / this.t;
    this.p95 = sorted[Math.min(n - 1, Math.floor(n * 0.95))]!;
    this.frames.length = 0; this.t = 0;
    if (this.visible) {
      const s = src(), i = r.info, c = r.domElement;
      this.el.textContent = [
        `FPS ${this.fps.toFixed(1)}   кадр ${this.frameMs.toFixed(1)} мс   p95 ${this.p95.toFixed(1)} мс`,
        `draw calls ${i.render.calls}   треугольники ${(i.render.triangles / 1000).toFixed(0)}k`,
        `объекты ${s.objects}   ячейки ${s.cells}   геометрии ${i.memory.geometries}   текстуры ${i.memory.textures}`,
        `память ресурсов ≈${s.memoryMB.toFixed(0)} МБ   голоса ${s.voices}`,
        `профиль ${s.profile}${s.auto ? ' (авто)' : ''}   ${c.width}×${c.height} (×${s.scale.toFixed(2)})`,
        s.extra,
      ].join('\n');
    }
    return true;
  }
}
