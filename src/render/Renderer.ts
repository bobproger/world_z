import { LinearSRGBColorSpace, NoToneMapping, WebGLRenderer } from 'three';
import type { QualityProfile } from '../perf/Quality';

export class UnsupportedError extends Error { override name = 'UnsupportedError'; }

/** WebGL 2 — базовый и обязательный режим: его поддерживает Android WebView. Тональная кривая лежит в самих шейдерах (glsl.ts). */
export class RenderHost {
  readonly gl: WebGLRenderer;
  scale = 1;
  onLost: (() => void) | null = null;
  onRestored: (() => void) | null = null;
  onResize: ((w: number, h: number) => void) | null = null;
  private cap = 1;

  constructor(private host: HTMLElement) {
    const canvas = document.createElement('canvas');
    // Сглаживание краёв у плиточной видеокарты Mali почти бесплатно: лишние отсчёты не покидают плитку.
    const opts: WebGLContextAttributes = { antialias: true, alpha: false, depth: true, stencil: false, powerPreference: 'high-performance' };
    const ctx = canvas.getContext('webgl2', opts);
    if (!ctx) throw new UnsupportedError('WebGL 2 недоступен');
    this.gl = new WebGLRenderer({ canvas, context: ctx, antialias: true, powerPreference: 'high-performance' });
    this.gl.outputColorSpace = LinearSRGBColorSpace; // цвет уже проявлен в шейдере
    this.gl.toneMapping = NoToneMapping;
    this.gl.shadowMap.enabled = false;
    this.gl.info.autoReset = false; // считаем все проходы кадра вместе
    host.append(canvas);
    canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); this.onLost?.(); });
    canvas.addEventListener('webglcontextrestored', () => this.onRestored?.());
    new ResizeObserver(() => this.apply()).observe(host);
  }

  setQuality(q: QualityProfile): void { this.cap = q.maxPixelRatio; this.apply(); }
  setScale(s: number): void { this.scale = s; this.apply(); }

  apply(): void {
    const w = Math.max(1, this.host.clientWidth), h = Math.max(1, this.host.clientHeight);
    const native = devicePixelRatio || 1;
    this.gl.setPixelRatio(Math.min(native, Math.min(native, this.cap) * this.scale)); // чётче родного экрана рисовать незачем
    this.gl.setSize(w, h, false);
    this.onResize?.(w, h);
  }
}
