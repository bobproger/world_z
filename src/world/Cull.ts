import { Frustum, Matrix4, type PerspectiveCamera } from 'three';

/** Отсечение: пирамида взгляда и тени домов. Дом закрывает всё, что целиком лежит в его «тени» от глаза игрока. */
export class Cull {
  private f = new Frustum();
  private m = new Matrix4();
  private planes = new Float32Array(24);
  /** Для каждого дома: две боковые прямые из глаза и видимые отсюда стены. */
  private occ: Array<{ ax: number; az: number; bx: number; bz: number; faces: Array<{ nx: number; nz: number; nd: number }>; near: number; k: number }> = [];
  private x = 0; private y = 0; private z = 0;
  private flip = 0; private mirror = false;

  constructor(private blocks: number[][], private roof = 14.2) {}

  /** mirrorY — уровень воды: вместо камеры отражаем коробки. */
  set(c: PerspectiveCamera, mirrorY: number | null): void {
    this.m.multiplyMatrices(c.projectionMatrix, c.matrixWorldInverse);
    this.f.setFromProjectionMatrix(this.m);
    this.f.planes.forEach((p, i) => { this.planes[i * 4] = p.normal.x; this.planes[i * 4 + 1] = p.normal.y; this.planes[i * 4 + 2] = p.normal.z; this.planes[i * 4 + 3] = p.constant; });
    this.mirror = mirrorY !== null; this.flip = 2 * (mirrorY ?? 0);
    const e = c.position; this.x = e.x; this.y = e.y; this.z = e.z;
    this.occ.length = 0;
    for (const [cx, cz, hl, hw, dx, dz] of this.blocks as Array<[number, number, number, number, number, number]>) {
      const lx = (e.x - cx) * dx + (e.z - cz) * dz, lz = -(e.x - cx) * dz + (e.z - cz) * dx;
      if (Math.abs(lx) < hl + 0.3 && Math.abs(lz) < hw + 0.3) continue; // стоим в подъезде
      // Углы дома в плоскости: крайние слева и справа дают клин.
      const P = [[-hl, -hw], [hl, -hw], [hl, hw], [-hl, hw]].map(([a, b]) => [cx + a! * dx - b! * dz - e.x, cz + a! * dz + b! * dx - e.z] as const);
      let a = P[0]!, b = P[0]!;
      for (const p of P) { if (a[0] * p[1] - a[1] * p[0] > 0) a = p; if (b[0] * p[1] - b[1] * p[0] < 0) b = p; }
      // Стены, обращённые к игроку: одна или две, если дом виден с угла. Закрыто только то, что дальше их обеих.
      const f: Array<[number, number, number]> = [];
      if (Math.abs(lx) > hl) f.push([dx * Math.sign(lx), dz * Math.sign(lx), hl]);
      if (Math.abs(lz) > hw) f.push([-dz * Math.sign(lz), dx * Math.sign(lz), hw]);
      let near = 0; const faces = f.map(([nx, nz, h]) => { const nd = nx * cx + nz * cz + h; near = Math.max(near, nx * e.x + nz * e.z - nd); return { nx, nz, nd }; });
      this.occ.push({ ax: a[0], az: a[1], bx: b[0], bz: b[1], faces, near, k: (this.roof - e.y) / Math.max(0.5, near) });
    }
  }

  box(x0: number, y0: number, z0: number, x1: number, y1: number, z1: number): boolean {
    let lo = y0, hi = y1;
    if (this.mirror) { lo = this.flip - y1; hi = this.flip - y0; }
    const p = this.planes;
    for (let i = 0; i < 24; i += 4) {
      const a = p[i]!, b = p[i + 1]!, c = p[i + 2]!;
      if (a * (a > 0 ? x1 : x0) + b * (b > 0 ? hi : lo) + c * (c > 0 ? z1 : z0) + p[i + 3]! < 0) return false;
    }
    return this.mirror || !this.hidden(x0, z0, x1, z1, y1);
  }

  private hidden(x0: number, z0: number, x1: number, z1: number, top: number): boolean {
    next: for (const o of this.occ) {
      for (let i = 0; i < 4; i++) {
        const wx = i & 1 ? x1 : x0, wz = i & 2 ? z1 : z0, x = wx - this.x, z = wz - this.z;
        let depth = 1e9;                                           // сколько метров за ближними стенами
        for (const q of o.faces) depth = Math.min(depth, q.nd - (q.nx * wx + q.nz * wz));
        if (depth < 0.6) continue next;
        if (o.ax * z - o.az * x > 0 || o.bx * z - o.bz * x < 0) continue next;
        // Линия взгляда над крышей поднимается с расстоянием: высокое дальнее дерево из-за дома видно.
        if (top > this.y + o.k * (depth + o.near)) continue next;
      }
      return true;
    }
    return false;
  }

  /** Расстояние от глаза до коробки. */
  dist(x0: number, y0: number, z0: number, x1: number, y1: number, z1: number): number {
    const dx = Math.max(x0 - this.x, 0, this.x - x1), dy = Math.max(y0 - this.y, 0, this.y - y1), dz = Math.max(z0 - this.z, 0, this.z - z1);
    return Math.sqrt(dx * dx + dy * dy + dz * dz);
  }
}
