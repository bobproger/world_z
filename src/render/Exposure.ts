const SHADE = 1.25;

/**
 * Автоэкспозиция без чтения кадра: поправка измерена заранее для сетки точек и восьми направлений.
 * Как у глаза, к тени привыкаем за секунду с небольшим, а к свету быстрее.
 */
export class ExposureMap {
  private ev = 0;
  private readonly nx: number;
  private readonly nz: number;

  constructor(private data: Int8Array, private cell: number, private rect: readonly [number, number, number, number]) {
    this.nx = Math.ceil(rect[2] / cell);
    this.nz = Math.ceil(rect[3] / cell);
  }

  /** Множитель экспозиции для точки и взгляда. */
  update(x: number, z: number, yaw: number, pitch: number, dt: number): number {
    const gx = (x - this.rect[0]) / this.cell - 0.5, gz = (z - this.rect[1]) / this.cell - 0.5, gd = (((yaw / (Math.PI * 2)) % 1) + 1) * 8;
    const ix = Math.floor(gx), iz = Math.floor(gz), id = Math.floor(gd);
    let target = 0;
    for (let k = 0; k < 8; k++) {
      const a = k & 1, b = (k >> 1) & 1, c = k >> 2;
      const w = (a ? gx - ix : 1 - gx + ix) * (b ? gz - iz : 1 - gz + iz) * (c ? gd - id : 1 - gd + id);
      const cx = Math.min(this.nx - 1, Math.max(0, ix + a)), cz = Math.min(this.nz - 1, Math.max(0, iz + b));
      target += w * (this.data[(cz * this.nx + cx) * 8 + ((id + c) % 8)] ?? 0) / 64;
    }
    if (target > 0) target *= SHADE; // кривая проявки контрастная: в тени диафрагму нужно открыть заметнее
    if (pitch > 0.25) target *= Math.max(0, 1 - (pitch - 0.25) * 1.6); // в кадре небо: осветлять его незачем
    this.ev += (target - this.ev) * (1 - Math.exp(-dt / (target > this.ev ? 1.3 : 0.6)));
    return Math.pow(2, this.ev);
  }
}
