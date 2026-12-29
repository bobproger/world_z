import { BufferAttribute, BufferGeometry } from 'three';

const CLUMPS = 22, EACH = 20;
/** Травинок в кусте 2×2 м. */
export const BLADES = CLUMPS * CLUMPS * EACH;
/** Точек, рёбер и треугольников травинки на трёх уровнях: вблизи она изогнута, вдали — один треугольник. */
const LEVELS = [[0, 1, 2, 1, 3, 2, 2, 3, 4, 3, 5, 4, 4, 5, 6], [0, 1, 4, 1, 5, 4, 4, 5, 6], [0, 1, 6]] as const;
export const PER_BLADE = LEVELS.map((l) => l.length);
export const LEVEL_AT = LEVELS.map((_, i) => LEVELS.slice(0, i).reduce((a, l) => a + l.length * BLADES, 0));

/**
 * Куст травы: травинки растут пучками, у пучка общий рост и вид. Порядок такой, что первые N травинок — тот же газон, только реже:
 * густота меняется с расстоянием без рисунка.
 */
export function turfGeometry(): BufferGeometry {
  let s = 20250611;
  const rnd = (): number => { s = (Math.imul(s ^ (s >>> 15), 0x2c1b3c6d) + 0x9e3779b9) | 0; let t = Math.imul(s ^ (s >>> 13), 0x297a2d39); t ^= t >>> 16; return (t >>> 0) / 4294967296; };
  const clumps = Array.from({ length: CLUMPS * CLUMPS }, (_, i) => {
    const k = rnd();
    return { x: ((i % CLUMPS) + 0.5 + (rnd() - 0.5) * 1.1) / CLUMPS, z: (Math.floor(i / CLUMPS) + 0.5 + (rnd() - 0.5) * 1.1) / CLUMPS, tall: 0.35 + 0.65 * rnd(), broad: k < 0.05, dry: k > 0.93, r: 0.008 + 0.05 * rnd() * rnd(), tone: rnd() };
  });
  for (let i = clumps.length - 1; i > 0; i--) { const j = Math.floor(rnd() * (i + 1)); [clumps[i], clumps[j]] = [clumps[j]!, clumps[i]!]; }
  const root = new Uint16Array(BLADES * 7 * 2), dir = new Int8Array(BLADES * 7 * 4), shape = new Uint8Array(BLADES * 7 * 4), T = [0, 0, 0.34, 0.34, 0.68, 0.68, 1], S = [0, 1, 0, 1, 0, 1, 0.5];
  let v = 0;
  for (let e = 0; e < EACH; e++) for (const c of clumps) {
    // Треть травинок стоит сама по себе между пучками: без них видно, что газон собран из кустиков.
    const alone = e % 3 === 2, a = rnd() * Math.PI * 2, far = alone ? 0.03 + 0.06 * rnd() : Math.sqrt(rnd()) * c.r, broad = c.broad && !alone && e < 10, lean = broad ? 0.7 + 0.3 * rnd() : Math.min(1, 0.15 + 0.6 * rnd() + (alone ? 0.1 : (far / c.r) * 0.25));
    const x = Math.min(1, Math.max(0, c.x + Math.cos(a) * far)), z = Math.min(1, Math.max(0, c.z + Math.sin(a) * far));
    const up = Math.max(-0.9, ((alone ? 0.3 + 0.4 * rnd() : c.tall) * (0.5 + 0.5 * rnd())) * 2 - 1), tone = Math.min(1, c.dry && rnd() < 0.6 ? 0.92 + 0.07 * rnd() : (c.tone * 0.5 + rnd() * 0.5) * 0.93), wide = broad ? 0.52 + 0.45 * rnd() : 0.49 * rnd();
    const ax = a + (rnd() - 0.5) * 1.2;
    for (let p = 0; p < 7; p++, v++) {
      root[v * 2] = x * 65535; root[v * 2 + 1] = z * 65535;
      dir[v * 4] = Math.cos(ax) * 127; dir[v * 4 + 1] = Math.sin(ax) * 127; dir[v * 4 + 2] = (lean * 2 - 1) * 127; dir[v * 4 + 3] = up * 127;
      shape[v * 4] = T[p]! * 255; shape[v * 4 + 1] = S[p]! * 255; shape[v * 4 + 2] = wide * 255; shape[v * 4 + 3] = tone * 255;
    }
  }
  const index = new Uint32Array(PER_BLADE.reduce((a, b) => a + b, 0) * BLADES); let k = 0;
  for (const l of LEVELS) for (let b = 0; b < BLADES; b++) for (const p of l) index[k++] = b * 7 + p;
  const g = new BufferGeometry();
  g.setAttribute('aRoot', new BufferAttribute(root, 2, true)); g.setAttribute('aDir', new BufferAttribute(dir, 4, true)); g.setAttribute('aShape', new BufferAttribute(shape, 4, true));
  g.setIndex(new BufferAttribute(index, 1));
  return g;
}
