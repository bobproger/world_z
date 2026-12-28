import { Euler, Frustum, InstancedBufferAttribute, InstancedMesh, Matrix4, Quaternion, Sphere, Vector3, Vector4, type BufferGeometry, type Material, type Scene } from 'three';

interface Cell { x: number; z: number; y: number; from: number; n: number; matrices: Float32Array | null; near: number; far: number }

/**
 * Трава и мелкий мусор. Экземпляры лежат по ячейкам в случайном порядке, поэтому плотность с расстоянием
 * снижается простым уменьшением числа, а край исчезновения сглаживает шейдер. Все видимые ячейки
 * собираются в два общих буфера (ближний и дальний вид): поле стоит двух вызовов отрисовки, а не сотни.
 */
export class ScatterField {
  active = 0;
  private cells: Cell[] = [];
  private s = new Sphere();
  private nearMesh: InstancedMesh;
  private farMesh: InstancedMesh | null;
  private signature = -1;

  /** Запись: x y z, yaw, scale, tiltX, tiltZ — 7 чисел float32. */
  constructor(private data: Float32Array, private size: number, near: BufferGeometry, far: BufferGeometry | null, material: Material, private fade: Vector4 | null, scene: Scene) {
    const n = data.length / 7; // файл отсортирован по ячейкам инструментом сборки
    let start = 0, key = '';
    for (let i = 0; i <= n; i++) {
      const cx = i < n ? Math.floor(data[i * 7]! / size) : 0, cz = i < n ? Math.floor(data[i * 7 + 2]! / size) : 0, k = i < n ? `${cx},${cz}` : '';
      if (k === key) continue;
      if (i > start) this.cells.push({ x: (Math.floor(data[start * 7]! / size) + 0.5) * size, z: (Math.floor(data[start * 7 + 2]! / size) + 0.5) * size, y: data[start * 7 + 1]!, from: start, n: i - start, matrices: null, near: 0, far: 0 });
      start = i; key = k;
    }
    const mk = (g: BufferGeometry): InstancedMesh => {
      const im = new InstancedMesh(g, material, 256);
      im.frustumCulled = false; im.receiveShadow = true; im.matrixAutoUpdate = false; im.count = 0; im.visible = false;
      scene.add(im);
      return im;
    };
    this.nearMesh = mk(near);
    this.farMesh = far ? mk(far) : null;
  }

  update(cam: Vector3, frustum: Frustum, radius: number, density: number, split: number, hidden: ((x: number, z: number) => boolean) | null): void {
    this.fade?.set(cam.x, cam.z, radius * 0.62, radius);
    const half = this.size * 0.71;
    let budget = 3; // не больше трёх новых ячеек за кадр — без рывков при ходьбе
    let sig = 7, near = 0, far = 0;
    for (const c of this.cells) {
      const d = Math.hypot(c.x - cam.x, c.z - cam.z);
      c.near = c.far = 0;
      if (d > radius + half) { if (c.matrices && d > radius + half + 8) c.matrices = null; continue; }
      if (!c.matrices) { if (budget-- <= 0) continue; this.build(c); }
      this.s.center.set(c.x, c.y, c.z); this.s.radius = half + 1.2;
      if (!frustum.intersectsSphere(this.s) || (d > 9 && hidden?.(c.x, c.z))) continue;
      // Плотность округляется ступенями: иначе буфер пришлось бы собирать на каждом шаге.
      const k = density * (1 - 0.55 * Math.min(1, Math.max(0, d - 4) / radius));
      const cnt = Math.max(1, Math.min(c.n, Math.round(c.n * Math.round(k * 12) / 12)));
      if (this.farMesh && d > split) { c.far = cnt; far += cnt; } else { c.near = cnt; near += cnt; }
      sig = (Math.imul(sig, 31) + c.from * 2 + cnt * 7 + (c.far ? 1 : 0)) | 0;
    }
    this.active = near + far;
    if (sig === this.signature) return;
    this.signature = sig;
    this.fill(this.nearMesh, near, (c) => c.near);
    if (this.farMesh) this.fill(this.farMesh, far, (c) => c.far);
  }

  /** Во время загрузки готовим ближние ячейки сразу. */
  prime(cam: Vector3, radius: number): void { for (const c of this.cells) if (!c.matrices && Math.hypot(c.x - cam.x, c.z - cam.z) < radius + this.size) this.build(c); }

  private fill(im: InstancedMesh, n: number, take: (c: Cell) => number): void {
    im.visible = n > 0;
    im.count = n;
    if (!n) return;
    if (im.instanceMatrix.count < n) { // растим с запасом, старый буфер на видеокарте освобождаем
      im.dispose();
      im.instanceMatrix = new InstancedBufferAttribute(new Float32Array(Math.ceil(n * 1.4) * 16), 16);
    }
    const a = im.instanceMatrix.array as Float32Array;
    let o = 0;
    for (const c of this.cells) { const k = take(c); if (!k || !c.matrices) continue; a.set(c.matrices.subarray(0, k * 16), o); o += k * 16; }
    im.instanceMatrix.clearUpdateRanges();
    im.instanceMatrix.addUpdateRange(0, o);
    im.instanceMatrix.needsUpdate = true;
  }

  private build(c: Cell): void {
    const out = new Float32Array(c.n * 16), D = this.data;
    const m = new Matrix4(), q = new Quaternion(), e = new Euler(), p = new Vector3(), s = new Vector3();
    for (let i = 0; i < c.n; i++) {
      const o = (c.from + i) * 7;
      m.compose(p.set(D[o]!, D[o + 1]!, D[o + 2]!), q.setFromEuler(e.set(D[o + 5]!, D[o + 3]!, D[o + 6]!, 'YXZ')), s.setScalar(D[o + 4]!)).toArray(out, i * 16);
    }
    c.matrices = out;
  }
}
