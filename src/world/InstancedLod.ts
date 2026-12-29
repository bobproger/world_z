import { Frustum, InstancedMesh, Matrix4, Quaternion, Euler, Sphere, Vector3, type BufferGeometry, type Material, type Object3D, type Mesh, type Scene } from 'three';
import { LAYER } from '../render/layers';
import type { ProtoDef } from './types';

export interface Part { geometry: BufferGeometry; material: Material; depth?: Material }
export type PartResolver = (mesh: Mesh) => Part;

const HYSTERESIS = 0.12;

/**
 * Все экземпляры одной модели. Уровень выбирается по доле экрана, а не только по расстоянию,
 * с гистерезисом. Тени и отражение получают свои упрощённые уровни на отдельных слоях.
 */
export class InstancedLod {
  readonly count: number;
  visible = 0;
  private lods: InstancedMesh[][] = [];
  private near: InstancedMesh[] = [];
  private mirror: InstancedMesh[] = [];
  private level: Int8Array;
  private matrices: Float32Array;
  private centers: Float32Array;
  private radii: Float32Array;
  private sphere = new Sphere();

  constructor(private def: ProtoDef, model: Object3D, data: number[], resolve: PartResolver, scene: Scene) {
    this.count = data.length / 8;
    this.level = new Int8Array(this.count).fill(-1);
    this.matrices = new Float32Array(this.count * 16);
    this.centers = new Float32Array(this.count * 3);
    this.radii = new Float32Array(this.count);
    const m = new Matrix4(), q = new Quaternion(), e = new Euler(), p = new Vector3(), s = new Vector3();
    for (let i = 0; i < this.count; i++) {
      const [x, y, z, yaw, sc, tx, tz] = data.slice(i * 8, i * 8 + 8) as [number, number, number, number, number, number, number, number];
      m.compose(p.set(x, y, z), q.setFromEuler(e.set(tx, yaw, tz, 'YXZ')), s.setScalar(sc)).toArray(this.matrices, i * 16);
      this.centers.set([x, y + def.height * sc * 0.5, z], i * 3);
      this.radii[i] = def.radius * sc;
    }
    const make = (node: string, layer: number, full: boolean, cast: boolean): InstancedMesh[] => {
      const out: InstancedMesh[] = [];
      model.getObjectByName(node)?.traverse((o) => {
        const src = o as Mesh;
        if (!src.isMesh) return;
        const part = resolve(src);
        const im = new InstancedMesh(part.geometry, part.material, this.count);
        im.layers.set(layer);
        im.frustumCulled = false; // отсечение выполняется по каждому экземпляру ниже
        im.castShadow = cast;
        im.receiveShadow = true;
        if (part.depth) im.customDepthMaterial = part.depth;
        im.count = full ? this.count : 0;
        if (full) { im.instanceMatrix.array.set(this.matrices); im.instanceMatrix.needsUpdate = true; }
        im.matrixAutoUpdate = false;
        scene.add(im);
        out.push(im);
      });
      return out;
    };
    for (const l of def.lods) this.lods.push(make(l.node, LAYER.MAIN, false, false));
    const at = (i: number | undefined): string | null => (i === undefined ? null : (def.lods[Math.min(i, def.lods.length - 1)]?.node ?? null));
    const sh = at(def.shadowLod), sun = at(def.sunLod), re = at(def.reflectLod);
    if (sh) this.near = make(sh, LAYER.NEAR_SHADOW, false, true);
    if (sun) make(sun, LAYER.SUN_STATIC, true, true);
    if (re) this.mirror = make(re, LAYER.REFLECT, false, false);
  }

  private time = 0;
  private base: Float32Array | null = null;
  /** Вентиляторы: у каждого своя скорость, часть выключена. */
  spin(dt: number): void {
    const w = this.def.spin;
    if (!w) return;
    this.base ??= this.matrices.slice();
    this.time += dt;
    const B = this.base, M = this.matrices;
    for (let i = 0; i < this.count; i++) {
      const v = (i * 0.618034) % 1;
      if (v < 0.35) continue;
      const a = this.time * w * (0.7 + 0.5 * v), c = Math.cos(a), s = Math.sin(a), o = i * 16;
      for (let k = 0; k < 3; k++) { const x = B[o + k]!, y = B[o + 4 + k]!; M[o + k] = x * c + y * s; M[o + 4 + k] = y * c - x * s; }
    }
  }

  update(frustum: Frustum, cam: Vector3, tanHalfFov: number, bias: number, shadowC: Vector3, shadowR: number, shadowBox: Frustum, hidden: ((x: number, z: number) => boolean) | null, mirrorY: number | null, circle: number): void {
    const n = this.lods.length, fill = new Array<number>(n).fill(0);
    let sf = 0, mf = 0;
    this.visible = 0;
    for (let i = 0; i < this.count; i++) {
      const x = this.centers[i * 3]!, y = this.centers[i * 3 + 1]!, z = this.centers[i * 3 + 2]!, r = this.radii[i]!;
      if (this.near.length && shadowR > 0 && Math.hypot(x - shadowC.x, z - shadowC.z) < shadowR + r + 7) {
        this.sphere.center.set(x, y, z); this.sphere.radius = r;
        if (shadowBox.intersectsSphere(this.sphere)) { for (const im of this.near) copy16(this.matrices, i, im.instanceMatrix.array as Float32Array, sf); sf++; }
      }
      const flat = Math.hypot(x - cam.x, z - cam.z);
      if (flat - r > circle) continue; // за краем круга; порядок важен: тень от предмета за краем всё ещё нужна
      this.sphere.radius = r;
      if (mirrorY !== null && this.mirror.length && flat < 26 + r * 5) {
        this.sphere.center.set(x, 2 * mirrorY - y, z); // отражение видно там же, где зеркальная копия
        if (frustum.intersectsSphere(this.sphere) && !hidden?.(x, z)) { for (const im of this.mirror) copy16(this.matrices, i, im.instanceMatrix.array as Float32Array, mf); mf++; }
      }
      this.sphere.center.set(x, y, z);
      if (!frustum.intersectsSphere(this.sphere)) continue;
      const d = Math.max(0.1, Math.hypot(x - cam.x, y - cam.y, z - cam.z) - r * 0.5);
      const screen = (r / (d * tanHalfFov)) * bias;
      if (screen < (this.def.minScreen ?? 0) || (d > 6 && hidden?.(x, z))) continue;
      let l = this.level[i]!;
      const pick = (k: number): number => { let j = 0; while (j < n - 1 && k < this.def.lods[j]!.screen) j++; return j; };
      if (l < 0) l = pick(screen);
      else {
        const finer = pick(screen * (1 - HYSTERESIS)), coarser = pick(screen * (1 + HYSTERESIS));
        if (finer < l) l = finer; else if (coarser > l) l = coarser;
      }
      this.level[i] = l;
      const slot = fill[l]!++;
      for (const im of this.lods[l]!) copy16(this.matrices, i, im.instanceMatrix.array as Float32Array, slot);
      this.visible++;
    }
    this.lods.forEach((set, l) => { for (const im of set) commit(im, fill[l]!); });
    for (const im of this.near) commit(im, sf);
    if (mirrorY !== null) for (const im of this.mirror) commit(im, mf);
  }
}

function commit(im: InstancedMesh, n: number): void {
  im.visible = n > 0;
  im.count = n;
  if (!n) return;
  im.instanceMatrix.clearUpdateRanges();
  im.instanceMatrix.addUpdateRange(0, n * 16);
  im.instanceMatrix.needsUpdate = true;
}
function copy16(src: Float32Array, i: number, dst: Float32Array, j: number): void { for (let k = 0; k < 16; k++) dst[j * 16 + k] = src[i * 16 + k]!; }
