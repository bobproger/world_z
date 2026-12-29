interface TimerExt { TIME_ELAPSED_EXT: number; GPU_DISJOINT_EXT: number }

/** Время видеокарты по EXT_disjoint_timer_query_webgl2. Телефон может его не давать — тогда честно показываем «нет данных». */
export class GpuTimer {
  ms = 0;
  readonly available: boolean;
  private ext: TimerExt | null;
  private wait: WebGLQuery[] = [];
  private free: WebGLQuery[] = [];
  private open: WebGLQuery | null = null;

  constructor(private gl: WebGL2RenderingContext) {
    this.ext = gl.getExtension('EXT_disjoint_timer_query_webgl2') as TimerExt | null;
    this.available = !!this.ext;
  }

  begin(): void {
    if (!this.ext || this.wait.length > 4 || this.gl.isContextLost()) return;
    const q = this.free.pop() ?? this.gl.createQuery();
    if (!q) return;
    this.gl.beginQuery(this.ext.TIME_ELAPSED_EXT, q); this.open = q;
  }

  end(): void {
    const gl = this.gl, e = this.ext;
    if (!e) return;
    if (this.open) { gl.endQuery(e.TIME_ELAPSED_EXT); this.wait.push(this.open); this.open = null; }
    const bad = gl.getParameter(e.GPU_DISJOINT_EXT) as boolean;
    while (this.wait.length && (gl.getQueryParameter(this.wait[0]!, gl.QUERY_RESULT_AVAILABLE) as boolean)) {
      const q = this.wait.shift()!, t = (gl.getQueryParameter(q, gl.QUERY_RESULT) as number) / 1e6;
      this.free.push(q);
      if (!bad && t > 0 && t < 500) this.ms = this.ms === 0 ? t : this.ms * 0.9 + t * 0.1;
    }
  }

  /** После потери контекста старые запросы недействительны. */
  reset(): void { this.wait.length = this.free.length = 0; this.open = null; this.ms = 0; this.ext = this.gl.getExtension('EXT_disjoint_timer_query_webgl2') as TimerExt | null; }
}

/** Кто на самом деле рисует: видеокарта или процессор. Без ускорения WebView любые советы по графике бесполезны. */
export function gpuInfo(gl: WebGL2RenderingContext): { name: string; software: boolean } {
  const e = gl.getExtension('WEBGL_debug_renderer_info'), name = String(gl.getParameter(e ? e.UNMASKED_RENDERER_WEBGL : gl.RENDERER));
  return { name, software: /swiftshader|llvmpipe|softpipe|software|basic render/i.test(name) };
}
