import { BufferGeometry, DataTexture, FloatType, Mesh, NearestFilter, RGBAFormat, type Material } from 'three';

/**
 * Много кусков общей геометрии одним вызовом. Для three.js выглядит как BatchedMesh: рисование идёт через WEBGL_multi_draw,
 * а без расширения — циклом. Данные каждого куска шейдер читает из текстуры uDraw по gl_DrawID.
 */
export class Batch extends Mesh {
  readonly isBatchedMesh = true;
  readonly _multiDrawStarts: Int32Array;
  readonly _multiDrawCounts: Int32Array;
  _multiDrawCount = 0;
  readonly _matricesTexture = null;
  readonly _indirectTexture = null;
  readonly _colorsTexture = null;
  readonly data: DataTexture;
  readonly rows: Float32Array;
  triangles = 0;
  used = 0;
  private readonly bytes: number;

  /** texels — сколько четвёрок чисел у каждого куска. */
  constructor(geometry: BufferGeometry, material: Material, readonly max: number, readonly texels: number) {
    super(geometry, material);
    this._multiDrawStarts = new Int32Array(max);
    this._multiDrawCounts = new Int32Array(max);
    this.rows = new Float32Array(max * texels * 4);
    this.data = new DataTexture(this.rows, texels, max, RGBAFormat, FloatType);
    this.data.minFilter = this.data.magFilter = NearestFilter;
    this.bytes = geometry.index?.array instanceof Uint32Array ? 4 : 2;
    this.frustumCulled = false; this.matrixAutoUpdate = false; this.matrixWorldAutoUpdate = false;
  }

  begin(): void { this._multiDrawCount = this.used = 0; this.triangles = 0; }

  /** Добавляет кусок и возвращает смещение его данных в rows; −1 — места больше нет. */
  put(first: number, count: number): number {
    const i = this._multiDrawCount;
    if (i >= this.max || count <= 0) return -1;
    this._multiDrawStarts[i] = first * this.bytes; this._multiDrawCounts[i] = count;
    this._multiDrawCount = i + 1; this.triangles += count / 3;
    return i * this.texels * 4;
  }

  /** Одинаковые мелкие куски (снимки деревьев) рисуются одним отрезком, а шейдер находит строку данных по номеру вершины. */
  row(each: number): number {
    const i = this.used;
    if (i >= this.max) return -1;
    this.used = i + 1; this._multiDrawStarts[0] = 0; this._multiDrawCounts[0] = this.used * each; this._multiDrawCount = 1; this.triangles += each / 3;
    return i * this.texels * 4;
  }

  end(): void { this.visible = this._multiDrawCount > 0; if (this.visible) this.data.needsUpdate = true; }
}
