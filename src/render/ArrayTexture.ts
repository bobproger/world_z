import { ExternalTexture, type WebGLRenderer } from 'three';

export type Codec = 'srgb' | 'linear';
const ASTC = { 6: { srgb: 0x93d4, linear: 0x93b4 }, 8: { srgb: 0x93d7, linear: 0x93b7 } } as const;
export type Block = 6 | 8;
export const levelBytes = (w: number, h = w, block: Block = 6): number => Math.ceil(w / block) * Math.ceil(h / block) * 16;

interface Options { codec?: Codec; wrap?: 'clamp' | 'repeat'; aniso?: number; block?: Block; height?: number }

/**
 * Весь мир лежит в массивах ASTC. Отдельные драйверы (эмулятор Android) объявляют ASTC, но слой массива не принимают: без проверки
 * игрок увидел бы чёрный квартал без единой ошибки. Пробуем один блок при запуске.
 */
export function arraysWork(gl: WebGL2RenderingContext): boolean {
  while (gl.getError() !== gl.NO_ERROR) if (gl.isContextLost()) return true;
  const t = gl.createTexture(), f = ASTC[6].linear;
  gl.bindTexture(gl.TEXTURE_2D_ARRAY, t);
  gl.texStorage3D(gl.TEXTURE_2D_ARRAY, 1, f, 6, 6, 2);
  gl.compressedTexSubImage3D(gl.TEXTURE_2D_ARRAY, 0, 0, 0, 1, 6, 6, 1, f, new Uint8Array([0xfc, 0xfd, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0, 128, 0, 128, 0, 128, 255, 255]));
  const ok = gl.getError() === gl.NO_ERROR;
  gl.bindTexture(gl.TEXTURE_2D_ARRAY, null); gl.deleteTexture(t);
  return ok;
}

/** Массив сжатых картинок ASTC. Слои меняются по одному, поэтому страницы мира можно подгружать на ходу. */
export class ArrayTexture {
  readonly tex = new ExternalTexture(null);
  readonly bytes: number;
  private raw: WebGLTexture | null = null;
  private readonly height: number;
  private readonly block: Block;
  private readonly format: number;

  constructor(private r: WebGLRenderer, readonly size: number, readonly levels: number, readonly layers: number, private o: Options = {}) {
    this.height = o.height ?? size; this.block = o.block ?? 6; this.format = ASTC[this.block][o.codec ?? 'linear'];
    let b = 0;
    for (let l = 0; l < levels; l++) b += levelBytes(size >> l, this.height >> l, this.block);
    this.bytes = b * layers;
    this.create();
  }

  /** Создаёт хранилище заново: нужно и после потери контекста. */
  create(): void {
    const gl = this.r.getContext() as WebGL2RenderingContext;
    this.raw = gl.createTexture();
    this.tex.sourceTexture = this.raw;
    this.bind(gl);
    gl.texStorage3D(gl.TEXTURE_2D_ARRAY, this.levels, this.format, this.size, this.height, this.layers);
    gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
    gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    const w = this.o.wrap === 'repeat' ? gl.REPEAT : gl.CLAMP_TO_EDGE;
    gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_WRAP_S, w); gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_WRAP_T, w);
    const e = gl.getExtension('EXT_texture_filter_anisotropic');
    if (e) gl.texParameterf(gl.TEXTURE_2D_ARRAY, e.TEXTURE_MAX_ANISOTROPY_EXT, Math.min(this.o.aniso ?? 1, gl.getParameter(e.MAX_TEXTURE_MAX_ANISOTROPY_EXT) as number));
  }

  /** Заливает уровни from…to одного слоя; данные идут подряд от крупного уровня к мелкому. */
  uploadLevels(layer: number, data: Uint8Array, from: number, to: number): void {
    const gl = this.r.getContext() as WebGL2RenderingContext;
    this.bind(gl);
    let o = 0;
    for (let l = from; l < to; l++) {
      const w = this.size >> l, h = this.height >> l, b = levelBytes(w, h, this.block);
      gl.compressedTexSubImage3D(gl.TEXTURE_2D_ARRAY, l, 0, 0, layer, w, h, 1, this.format, data.subarray(o, o + b));
      o += b;
    }
  }
  upload(layer: number, data: Uint8Array): void { this.uploadLevels(layer, data, 0, this.levels); }

  private bind(gl: WebGL2RenderingContext): void { this.r.state.activeTexture(gl.TEXTURE0); this.r.state.bindTexture(gl.TEXTURE_2D_ARRAY, this.raw!); }
}
