import { Box3, BufferGeometry, type Frustum, type Mesh, type Vector3 } from 'three';

const THICK = 2;           // толщина ломтика, м
const WORTH = 900;         // меньше треугольников нарезать незачем
const MOST = 40;

interface Cut { geometry: BufferGeometry; from: Uint32Array; boxes: Box3[] }

/**
 * Дом или кусок двора, нарезанный ломтиками вдоль стороны. Треугольники в индексе лежат по порядку ломтиков,
 * поэтому видимую часть можно нарисовать одним вызовом — от первого нужного ломтика до последнего.
 * Квадратные куски нарезаны в обе стороны: в каждом кадре берётся та нарезка, где лишнего меньше.
 */
export class Slices {
  private constructor(private mesh: Mesh, private cuts: Cut[]) {}

  static of(mesh: Mesh): Slices | null {
    const g = mesh.geometry, index = g.index, pos = g.getAttribute('position');
    if (!index || index.count < WORTH * 3) return null;
    mesh.updateWorldMatrix(true, false);
    const n = index.count / 3, P = new Float32Array(pos.count * 3), M = mesh.matrixWorld.elements, all = new Box3();
    for (let i = 0; i < pos.count; i++) {
      const x = pos.getX(i), y = pos.getY(i), z = pos.getZ(i);
      for (let k = 0; k < 3; k++) P[i * 3 + k] = M[k]! * x + M[4 + k]! * y + M[8 + k]! * z + M[12 + k]!;
    }
    for (let i = 0; i < pos.count; i++) for (const [lo, hi, k] of [['x', 'x', 0], ['y', 'y', 1], ['z', 'z', 2]] as const) { const v = P[i * 3 + k]!; if (v < all.min[lo]) all.min[lo] = v; if (v > all.max[hi]) all.max[hi] = v; }
    const sx = all.max.x - all.min.x, sz = all.max.z - all.min.z, axes = sx > sz * 1.7 ? [0] : sz > sx * 1.7 ? [2] : [0, 2];
    const src = index.array, cuts: Cut[] = [];
    for (const k of axes) {
      const lo = k ? all.min.z : all.min.x, size = k ? sz : sx, S = Math.min(MOST, Math.max(1, Math.round(size / THICK)));
      if (S < 3) continue;
      const at = new Uint8Array(n), from = new Uint32Array(S + 1), boxes = Array.from({ length: S }, () => new Box3());
      for (let t = 0; t < n; t++) {
        const a = src[t * 3]!, b = src[t * 3 + 1]!, c = src[t * 3 + 2]!;
        const s = Math.min(S - 1, Math.max(0, Math.floor((((P[a * 3 + k]! + P[b * 3 + k]! + P[c * 3 + k]!) / 3 - lo) / size) * S)));
        at[t] = s; from[s + 1]!++;
        const { min, max } = boxes[s]!; // длинный треугольник раздвигает рамку своего ломтика: он не пропадёт раньше времени
        for (const v of [a, b, c]) {
          const x = P[v * 3]!, y = P[v * 3 + 1]!, z = P[v * 3 + 2]!;
          if (x < min.x) min.x = x; if (y < min.y) min.y = y; if (z < min.z) min.z = z;
          if (x > max.x) max.x = x; if (y > max.y) max.y = y; if (z > max.z) max.z = z;
        }
      }
      for (let s = 0; s < S; s++) from[s + 1]! += from[s]!;
      const put = from.slice(), out = index.clone();
      for (let t = 0; t < n; t++) { const o = put[at[t]!]!++ * 3; for (let v = 0; v < 3; v++) out.array[o + v] = src[t * 3 + v]!; }
      const geometry = cuts.length ? new BufferGeometry() : g; // вторая нарезка делит вершины с первой
      if (geometry !== g) { for (const [name, a] of Object.entries(g.attributes)) geometry.setAttribute(name, a); g.computeBoundingSphere(); geometry.boundingSphere = g.boundingSphere; }
      cuts.push({ geometry, from, boxes });
      geometry.setIndex(out);
    }
    return cuts.length ? new Slices(mesh, cuts) : null;
  }

  /** Оставляет в кадре только нужные ломтики. `shadow` — объём подробной тени, если предмет её бросает. */
  show(frustum: Frustum, p: Vector3, circle: number, shadow: Frustum | null): void {
    let best = this.cuts[0]!, a = 0, n = Infinity;
    for (const c of this.cuts) {
      const [x, k] = span(c, (b) => flat(b, p) <= circle && frustum.intersectsBox(b));
      if (k < n) { best = c; a = x; n = k; }
    }
    this.mesh.geometry = best.geometry;
    best.geometry.setDrawRange(a, n);
    this.mesh.visible = n > 0;
    if (!shadow) return;
    // Проход тени рисует ту же сетку, но свою часть: диапазон меняем прямо перед ним и возвращаем после.
    const [sa, sn] = span(best, (b) => shadow.intersectsBox(b));
    this.mesh.visible ||= sn > 0;
    this.mesh.onBeforeShadow = () => best.geometry.setDrawRange(sa, sn);
    this.mesh.onAfterShadow = () => best.geometry.setDrawRange(a, n);
  }

  dispose(): void { for (const c of this.cuts) c.geometry.dispose(); }
}

/** Начало и длина куска индекса от первого подходящего ломтика до последнего. */
function span(c: Cut, fits: (b: Box3) => boolean): [number, number] {
  let lo = -1, hi = -1;
  for (let s = 0; s < c.boxes.length; s++) if (c.from[s] !== c.from[s + 1] && fits(c.boxes[s]!)) { if (lo < 0) lo = s; hi = s; }
  return lo < 0 ? [0, 0] : [c.from[lo]! * 3, (c.from[hi + 1]! - c.from[lo]!) * 3];
}

/** Расстояние по земле: высота дома не должна прятать его раньше соседнего куста. */
export function flat(b: Box3, p: Vector3): number { return Math.hypot(Math.max(b.min.x - p.x, 0, p.x - b.max.x), Math.max(b.min.z - p.z, 0, p.z - b.max.z)); }
