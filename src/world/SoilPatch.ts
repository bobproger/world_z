import { BufferAttribute, BufferGeometry, InstancedMesh, Mesh, Sphere, Vector3, type Material, type Scene, type Vector4 } from 'three';
import { LAYER } from '../render/layers';
import type { WorldDef } from './types';

const CELLS = 104, STEP = 0.045, SNAP = STEP * 8;
const R0 = 1.65, R1 = 2.28; // здесь мелкий рельеф сходит на нет
const N = CELLS + 1;
const TUFT = 0.095; // шаг коротких травинок

const hash = (x: number, z: number): number => { let h = Math.imul(x, 374761393) + Math.imul(z, 668265263); h = Math.imul(h ^ (h >>> 13), 1274126177); return ((h ^ (h >>> 16)) >>> 0) / 4294967296; };
function noise(x: number, z: number): number {
  const i = Math.floor(x), j = Math.floor(z), a = x - i, b = z - j, u = a * a * (3 - 2 * a), v = b * b * (3 - 2 * b);
  const p = hash(i, j), q = hash(i + 1, j), r = hash(i, j + 1), s = hash(i + 1, j + 1);
  return p + (q - p) * u + (r - p) * v + (p - q - r + s) * u * v;
}

/**
 * Земля газона у ног игрока. Общая сетка квартала грубая: её треугольники длиной до 30 см, и вблизи бугры выглядят гранёными.
 * Здесь та же поверхность с шагом 4,5 см и рельефом скана: комья, ямки, кромки. Участок идёт за взглядом, общая сетка под ним опущена.
 */
export class SoilPatch {
  private mesh: Mesh;
  private pos = new Float32Array(N * N * 3);
  private nrm = new Float32Array(N * N * 3);
  private uv = new Float32Array(N * N * 2);
  private idx = new Uint16Array(CELLS * CELLS * 6);
  private sd = new Float32Array(N * N);
  private h: Uint16Array;
  private side: Int8Array;   // расстояние до кромки газона, 4 мм на единицу
  private amp: Uint8Array;
  private turf: Uint8Array;
  private tufts: InstancedMesh;
  private scan: Uint8Array;  // высоты скана почвы, 32 × 32 на один повтор
  private at = new Vector3(1e9, 0, 0);
  private geo = new BufferGeometry();

  constructor(buf: ArrayBuffer, private d: NonNullable<WorldDef['soil']>, mat: Material, scene: Scene, private sink: Vector4, tuft: { g: BufferGeometry; m: Material }, private radius: number) {
    const n = d.dims[0] * d.dims[1];
    this.h = new Uint16Array(buf, 0, n); this.side = new Int8Array(buf, n * 2, n); this.amp = new Uint8Array(buf, n * 3, n); this.turf = new Uint8Array(buf, n * 4, n); this.scan = new Uint8Array(buf, n * 5, 1024);
    const paint = new Uint8Array(N * N * 4), tint = new Uint8Array(N * N * 4);
    for (let i = 0; i < N * N; i++) { paint.set([255, 0, 51, 128], i * 4); tint.set([255, 255, 255, 0], i * 4); } // нулевая альфа: сам участок не опускается
    const g = this.geo;
    g.setAttribute('position', new BufferAttribute(this.pos, 3)); g.setAttribute('normal', new BufferAttribute(this.nrm, 3)); g.setAttribute('uv', new BufferAttribute(this.uv, 2));
    g.setAttribute('paint', new BufferAttribute(paint, 4, true)); g.setAttribute('tint', new BufferAttribute(tint, 4, true));
    g.setIndex(new BufferAttribute(this.idx, 1)); g.boundingSphere = new Sphere(new Vector3(), CELLS * STEP * 0.75);
    this.mesh = new Mesh(g, mat);
    this.mesh.name = 'soil_patch'; this.mesh.receiveShadow = true; this.mesh.matrixAutoUpdate = false; this.mesh.layers.set(LAYER.MAIN);
    scene.add(this.mesh);
    const side = Math.ceil((radius * 2) / TUFT) + 2;
    this.tufts = new InstancedMesh(tuft.g, tuft.m, Math.ceil(side * side * 0.8));
    this.tufts.name = 'turf_patch'; this.tufts.frustumCulled = false; this.tufts.receiveShadow = true; this.tufts.matrixAutoUpdate = false; this.tufts.layers.set(LAYER.MAIN);
    scene.add(this.tufts);
  }

  update(cam: Vector3, fx: number, fz: number): void {
    const f = Math.hypot(fx, fz) || 1;
    const cx = Math.round((cam.x + (fx / f) * 1.2) / SNAP) * SNAP, cz = Math.round((cam.z + (fz / f) * 1.2) / SNAP) * SNAP;
    if (cx === this.at.x && cz === this.at.z) return;
    this.at.set(cx, 0, cz);
    this.build(cx, cz);
    this.grow(cx, cz);
  }

  /** Короткая трава между крупными кочками. Место каждой травинки задаёт клетка мира, поэтому при ходьбе ничего не переезжает. */
  private grow(cx: number, cz: number): void {
    const { d, pos, sd, radius: R } = this, w = d.dims[0], half = (CELLS / 2) * STEP, a = this.tufts.instanceMatrix.array as Float32Array;
    let n = 0;
    for (let j = Math.floor((cz - R) / TUFT); j * TUFT < cz + R; j++) for (let i = Math.floor((cx - R) / TUFT); i * TUFT < cx + R; i++) {
      const r0 = hash(i, j), x = (i + r0) * TUFT, z = (j + hash(i + 911, j)) * TUFT, r = Math.hypot(x - cx, z - cz) / R;
      if (r > 1 || (n + 1) * 16 > a.length) continue;
      const gx = (x - cx + half) / STEP, gz = (z - cz + half) / STEP, u = Math.min(CELLS - 1, Math.floor(gx)), v = Math.min(CELLS - 1, Math.floor(gz)), k = v * N + u;
      if (sd[k]! < 0.03) continue;
      const cell = Math.min(d.dims[1] - 1, Math.max(0, Math.floor((z - d.origin[1]) / d.cell))) * w + Math.min(w - 1, Math.max(0, Math.floor((x - d.origin[0]) / d.cell)));
      const lush = this.turf[cell]! / 255 + (noise(x * 3.1, z * 3.1) - 0.5) * 0.5;
      if (lush < 0.30 + hash(i, j + 523) * 0.35) continue;
      const p = gx - u, q = gz - v, y0 = pos[k * 3 + 1]!, y = y0 + (pos[k * 3 + 4]! - y0) * p + (pos[(k + N) * 3 + 1]! - y0) * q;
      const s = (0.65 + 0.8 * hash(i + 77, j - 31)) * (0.7 + 0.5 * Math.min(1, lush)) * Math.min(1, (1 - r) * 3), t = hash(i - 5, j + 5) * 6.2832, c = Math.cos(t) * s, e = Math.sin(t) * s, o = n * 16;
      a.fill(0, o, o + 16);
      a[o] = c; a[o + 2] = -e; a[o + 5] = s; a[o + 8] = e; a[o + 10] = c; a[o + 12] = x; a[o + 13] = y; a[o + 14] = z; a[o + 15] = 1;
      n++;
    }
    this.tufts.count = n; this.tufts.visible = n > 0;
    this.tufts.instanceMatrix.clearUpdateRanges(); this.tufts.instanceMatrix.addUpdateRange(0, n * 16); this.tufts.instanceMatrix.needsUpdate = true;
  }

  private build(cx: number, cz: number): void {
    const { d, pos, nrm, uv, sd, idx } = this, [w, l] = d.dims, half = (CELLS / 2) * STEP;
    let k = 0, any = false, ym = 0;
    for (let j = 0; j < N; j++) for (let i = 0; i < N; i++, k++) {
      const x = cx - half + i * STEP, z = cz - half + j * STEP;
      const u = Math.min(w - 1.001, Math.max(0, (x - d.origin[0]) / d.cell - 0.5)), v = Math.min(l - 1.001, Math.max(0, (z - d.origin[1]) / d.cell - 0.5));
      const a = Math.floor(u), b = Math.floor(v), p = u - a, q = v - b, o = b * w + a;
      const w0 = (1 - p) * (1 - q), w1 = p * (1 - q), w2 = (1 - p) * q, w3 = p * q;
      const s = (this.side[o]! * w0 + this.side[o + 1]! * w1 + this.side[o + w]! * w2 + this.side[o + w + 1]! * w3) * 0.004;
      sd[k] = s;
      let y = d.min + (this.h[o]! * w0 + this.h[o + 1]! * w1 + this.h[o + w]! * w2 + this.h[o + w + 1]! * w3) * d.scale;
      const r = Math.hypot(x - cx, z - cz), t = Math.min(1, Math.max(0, (R1 - r) / (R1 - R0))), fade = t * t * (3 - 2 * t);
      if (s > -0.06) {
        any = true;
        const am = (this.amp[o]! / 255) * fade * Math.min(1, Math.max(0, s / 0.14));
        const su = (((x / d.scanSize) % 1) + 1) % 1, sv = (((z / d.scanSize) % 1) + 1) % 1;
        const sc = this.scan[(Math.floor(sv * 32) & 31) * 32 + (Math.floor(su * 32) & 31)]! / 255 - 0.4;
        const n1 = noise(x * 5.3 + 3.7, z * 5.3), n2 = noise(x * 11.7, z * 11.7 + 9.1), lump = Math.max(0, noise(x * 8.1 + 40, z * 8.1 - 17) - 0.62) * 0.05;
        y += am * ((n1 - 0.45) * 0.014 + (n2 - 0.45) * 0.013 + sc * 0.013 + lump);
      }
      y -= 0.035 * (1 - fade) + (s < 0 ? Math.min(0.2, -s * 4) : 0);
      pos[k * 3] = x; pos[k * 3 + 1] = y; pos[k * 3 + 2] = z; uv[k * 2] = x; uv[k * 2 + 1] = z; ym = y;
    }
    this.mesh.visible = any;
    this.sink.set(cx, cz, any ? 1 : 0, 0.065);
    if (!any) return;
    for (let j = 0, m = 0; j < N; j++) for (let i = 0; i < N; i++, m++) {
      const x0 = i ? m - 1 : m, x1 = i < CELLS ? m + 1 : m, z0 = j ? m - N : m, z1 = j < CELLS ? m + N : m;
      const gx = (pos[x1 * 3 + 1]! - pos[x0 * 3 + 1]!) / ((x1 - x0) * STEP), gz = (pos[z1 * 3 + 1]! - pos[z0 * 3 + 1]!) / (((z1 - z0) / N) * STEP);
      const q = 1 / Math.sqrt(gx * gx + gz * gz + 1);
      nrm[m * 3] = -gx * q; nrm[m * 3 + 1] = q; nrm[m * 3 + 2] = -gz * q;
    }
    let c = 0;
    for (let j = 0; j < CELLS; j++) for (let i = 0; i < CELLS; i++) {
      const a = j * N + i, b = a + 1, e = a + N, f = e + 1;
      if (sd[a]! < -0.05 && sd[b]! < -0.05 && sd[e]! < -0.05 && sd[f]! < -0.05) continue;
      const dx = (i + 0.5) * STEP - half, dz = (j + 0.5) * STEP - half;
      if (dx * dx + dz * dz > R1 * R1) continue; // углы квадрата всё равно ниже общей сетки
      if ((i + j) & 1) { idx[c++] = a; idx[c++] = e; idx[c++] = b; idx[c++] = b; idx[c++] = e; idx[c++] = f; }
      else { idx[c++] = a; idx[c++] = e; idx[c++] = f; idx[c++] = a; idx[c++] = f; idx[c++] = b; }
    }
    const g = this.geo;
    g.setDrawRange(0, c); g.boundingSphere!.center.set(cx, ym, cz);
    for (const n of ['position', 'normal', 'uv']) (g.getAttribute(n) as BufferAttribute).needsUpdate = true;
    g.getIndex()!.needsUpdate = true;
  }
}
