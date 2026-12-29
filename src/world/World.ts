import { Box3, Frustum, Matrix4, Mesh, Vector3, type Material, type Object3D, type PerspectiveCamera, type Scene } from 'three';
import type { Assets } from '../resources/Assets';
import type { MaterialLibrary } from '../materials/MaterialLibrary';
import type { QualityProfile } from '../perf/Quality';
import { LAYER } from '../render/layers';
import { InstancedLod } from './InstancedLod';
import { Life } from './Life';
import { ScatterField } from './ScatterField';
import { Slices, flat } from './Slices';
import { SoilPatch } from './SoilPatch';
import type { StaticDef, WorldDef } from './types';

interface Chunk { def: StaticDef; box: Box3; root: Object3D | null; loading: boolean; detail: boolean; index: number; near: Mesh[]; far: Mesh[]; mirror: Mesh[]; level: number; slices: Map<Mesh, Slices> }

/** Ближе этого расстояния (м) постоянная геометрия рисуется полностью, дальше — упрощённой. */
const FAR = { b: 16, g: 9, c: 9 } as const;
const VERY_FAR = 80;

/** Квартал: постоянная архитектура, подгружаемые детальные ячейки, экземпляры с LOD, трава и мусор. */
export class World {
  chunksLoaded = 0;
  visibleObjects = 0;
  private chunks: Chunk[] = [];
  private lods: InstancedLod[] = [];
  private fields: Array<{ f: ScatterField; kind: 'grass' | 'debris'; split: number }> = [];
  private water: Uint8Array | null = null;
  private pvs: Uint8Array | null = null;
  private frustum = new Frustum();
  private vp = new Matrix4();
  private lastPvs = -1;
  private life: Life | null = null;
  private soil: SoilPatch | null = null;
  private fwd = new Vector3();
  /** Уровень воды для отбора отражений; null — зеркальный проход сейчас не рисуется. */
  mirrorY: number | null = null;
  /** Дальше этого расстояния (м) от игрока ничего не рисуем: край круга растворяется в шейдере. */
  circle = Infinity;
  /** Множитель детализации: круг совсем мал, а треугольников всё ещё много. Ближнее не страдает: оно крупное на экране. */
  ease = 1;

  constructor(readonly def: WorldDef, private scene: Scene, private assets: Assets, private lib: MaterialLibrary, private q: QualityProfile) {}

  /** Базовая геометрия нужна сразу: без неё нет ни теней, ни силуэта улицы. */
  async loadBase(spawn: Vector3): Promise<void> {
    const w = this.def;
    this.chunks = w.statics.map((def, index) => ({
      def, index, root: null, loading: false, detail: def.detailRadius !== undefined, near: [], far: [], mirror: [], level: 0, slices: new Map(),
      box: new Box3(new Vector3(def.box[0], def.box[1], def.box[2]), new Vector3(def.box[3], def.box[4], def.box[5])),
    }));
    const now = this.chunks.filter((c) => !c.detail || c.box.distanceToPoint(spawn) < this.reach(c) + 6);
    await Promise.all([
      ...now.map((c) => this.loadChunk(c)),
      ...Object.entries(w.protos).map(async ([id, p]) => {
        const data = w.instances[id];
        if (data?.length) this.lods.push(new InstancedLod(p, await this.assets.model(p.url), data, this.lib.resolve, this.scene));
      }),
      ...w.scatter.map(async (s) => {
        const [buf, model] = await Promise.all([this.assets.binary(s.file), this.assets.model(w.protos[s.proto]!.url)]);
        const part = (n: string): { g: Mesh['geometry']; m: Material } | null => {
          let found: Mesh | null = null;
          model.getObjectByName(n)?.traverse((o) => { if (!found && (o as Mesh).isMesh) found = o as Mesh; });
          return found ? { g: (found as Mesh).geometry, m: this.lib.resolve(found).material } : null;
        };
        const near = part('lod0'), far = part('lod1');
        if (!near) throw new Error(`В ${s.proto} нет узла lod0`);
        const f = new ScatterField(new Float32Array(buf), s.cell, near.g, far?.g ?? null, near.m, this.lib.fades.get(near.m.name)?.fade ?? null, this.scene);
        this.fields.push({ f, kind: s.radius, split: s.lodSplit ?? 5 });
      }),
      (async () => { this.water = new Uint8Array(await this.assets.binary(w.water.file)); })(),
      (async () => { if (w.soil && this.q.turfRadius > 0) {
          const [buf, model] = await Promise.all([this.assets.binary(w.soil.file), this.assets.model(w.protos['turf']!.url)]);
          let tuft: Mesh | null = null;
          model.traverse((o) => { if ((o as Mesh).isMesh) tuft = o as Mesh; });
          if (tuft) this.soil = new SoilPatch(buf, w.soil, this.lib.get('soil'), this.scene, this.lib.soilSink, { g: (tuft as Mesh).geometry, m: this.lib.resolve(tuft).material }, this.q.turfRadius);
        }
      })(),
      (async () => { if (w.pvs) this.pvs = new Uint8Array(await this.assets.binary(w.pvs.file)); })(),
    ]);
    if (w.life) {
      const model = w.protos['litter'] ? await this.assets.model(w.protos['litter'].url) : null;
      let leaf: { geometry: Mesh['geometry']; material: Material } | null = null;
      model?.traverse((o) => { if (!leaf && (o as Mesh).isMesh) leaf = { geometry: (o as Mesh).geometry, material: this.lib.get('litter_fly') }; }); // рисунок летящего листа не зависит от места
      this.life = new Life(this.scene, w.life.crowns, w.life.drips, leaf, this.q.grassDensity);
    }
    for (const x of this.fields) x.f.prime(spawn, x.kind === 'grass' ? this.q.grassRadius : this.q.debrisRadius);
  }

  private reach(c: Chunk): number { return Math.min(this.q.activeRadius, (c.def.detailRadius ?? 0) * this.q.lodBias * this.ease); }

  private async loadChunk(c: Chunk): Promise<void> {
    c.loading = true;
    try {
      const root = await this.assets.model(c.def.url);
      const hasFar = !c.detail && root.children.some((n) => n.name.startsWith('far_'));
      root.traverse((o) => {
        const m = o as Mesh;
        if (!m.isMesh) return;
        const part = this.lib.resolve(m);
        m.material = part.material;
        m.receiveShadow = true;
        m.matrixAutoUpdate = false;
        // Имя узла описывает назначение: sun — тень солнца, reflect — отражение, иначе основная картинка.
        const node = m.name + ' ' + (m.parent?.name ?? '');
        if (node.includes('sun_')) { m.layers.set(LAYER.SUN_STATIC); m.layers.enable(LAYER.NEAR_SHADOW); m.castShadow = true; }
        else if (node.includes('reflect_')) m.layers.set(LAYER.REFLECT);
        else if (node.includes('mirror_')) { m.layers.set(LAYER.REFLECT); c.mirror.push(m); }
        else if (node.includes('far_')) { m.layers.disableAll(); c.far.push(m); }
        else if (hasFar) c.near.push(m);
        if (c.detail && !node.includes('nocast_')) { m.layers.enable(LAYER.NEAR_SHADOW); m.castShadow = true; c.near.push(m); }
      });
      for (const m of [...c.near, ...c.far]) { const s = Slices.of(m); if (s) c.slices.set(m, s); }
      c.root = root; c.level = 0;
      this.scene.add(root);
      this.chunksLoaded++;
    } finally { c.loading = false; }
  }

  private unload(c: Chunk): void {
    if (!c.root) return;
    this.scene.remove(c.root);
    c.root.traverse((o) => { if ((o as Mesh).isMesh) (o as Mesh).geometry.dispose(); });
    for (const s of c.slices.values()) s.dispose();
    c.slices.clear();
    c.root = null; c.near.length = 0;
    this.chunksLoaded--;
  }

  /** Видимость, рассчитанная заранее лучами: строка — где стоит игрок, столбец — что может быть видно. */
  private pvsRow(x: number, z: number): number {
    const p = this.def.pvs;
    if (!p || !this.pvs) return -1;
    const cx = Math.floor((x - p.origin[0]) / p.cell), cz = Math.floor((z - p.origin[1]) / p.cell);
    return cx < 0 || cz < 0 || cx >= p.dims[0] || cz >= p.dims[1] ? -1 : cz * p.dims[0] + cx;
  }

  hidden = (x: number, z: number): boolean => {
    const p = this.def.pvs;
    if (this.lastPvs < 0 || !p || !this.pvs) return false;
    const to = this.pvsRow(x, z);
    if (to < 0) return false;
    const n = p.dims[0] * p.dims[1], bit = this.lastPvs * n + to;
    return ((this.pvs[bit >> 3]! >> (bit & 7)) & 1) === 0;
  };

  /** Детальная ячейка скрыта, если из клетки игрока не видно ни её центра, ни углов. */
  private chunkHidden(c: Chunk): boolean {
    const b = c.box;
    return this.hidden((b.min.x + b.max.x) / 2, (b.min.z + b.max.z) / 2) && this.hidden(b.min.x, b.min.z) && this.hidden(b.max.x, b.min.z) && this.hidden(b.min.x, b.max.z) && this.hidden(b.max.x, b.max.z);
  }

  animate(dt: number, cam: Vector3): void {
    for (const l of this.lods) l.spin(dt);
    this.life?.update(dt, cam);
  }

  update(cam: PerspectiveCamera, shadowC: Vector3, shadowR: number, shadowBox: Frustum): void {
    const p = cam.position;
    this.vp.multiplyMatrices(cam.projectionMatrix, cam.matrixWorldInverse);
    this.frustum.setFromProjectionMatrix(this.vp);
    this.lastPvs = this.pvsRow(p.x, p.z);
    if (this.soil) { cam.getWorldDirection(this.fwd); this.soil.update(p, this.fwd.x, this.fwd.z); }
    const tan = Math.tan((cam.fov * Math.PI) / 360);
    this.visibleObjects = 0;
    const bias = this.q.lodBias * this.ease;
    for (const l of this.lods) { l.update(this.frustum, p, tan, bias, shadowC, shadowR, shadowBox, this.hidden, this.mirrorY, this.circle); this.visibleObjects += l.visible; }
    for (const x of this.fields) {
      const g = x.kind === 'grass';
      x.f.update(p, this.frustum, Math.min(this.circle, g ? this.q.grassRadius : this.q.debrisRadius), g ? this.q.grassDensity : 1, x.split * bias, this.hidden);
      this.visibleObjects += x.f.active;
    }
    for (const c of this.chunks) {
      if (!c.detail) {
        if (!c.root) continue;
        c.root.visible = flat(c.box, p) < this.circle;
        if (!c.root.visible) continue;
        this.visibleObjects++;
        const lim = (FAR[c.def.id[0] as keyof typeof FAR] ?? 12) * bias, d = c.box.distanceToPoint(p);
        if (!c.far.length) { this.slice(c, c.near, p, shadowBox); continue; }
        const very = VERY_FAR * bias, h = (l: number): number => (c.level >= l ? 0.92 : 1);
        const level = c.mirror.length && d > very * h(2) ? 2 : d > lim * h(1) ? 1 : 0;
        if (level === c.level) { this.slice(c, level ? c.far : c.near, p, shadowBox); continue; }
        c.level = level; // переключаем слой, а не visible: у отражения и теней свои наборы
        const on = (list: Mesh[], v: boolean): void => { for (const m of list) if (v) m.layers.enable(LAYER.MAIN); else m.layers.disable(LAYER.MAIN); };
        on(c.near, level === 0); on(c.far, level === 1); on(c.mirror, level === 2);
        this.slice(c, level ? c.far : c.near, p, shadowBox);
        continue;
      }
      const d = c.box.distanceToPoint(p), r = Math.min(this.reach(c), this.circle);
      if (!c.root && !c.loading && d < r + 8) void this.loadChunk(c).catch((e: unknown) => console.warn(e)); // соседняя ячейка заранее
      else if (c.root && d > r + 22) this.unload(c);
      if (c.root) { c.root.visible = d < r && !this.chunkHidden(c); if (c.root.visible) this.visibleObjects++;
        const cast = d < 9; // тень скобы или прутка дальше девяти метров тоньше пикселя карты
        if (c.near.length && c.near[0]!.castShadow !== cast) for (const m of c.near) m.castShadow = cast;
        if (c.root.visible) this.slice(c, c.near, p, shadowBox); }
    }
  }

  /** Рисуем только ломтики, которые видны. Тени нужна своя часть предмета: она падает и из-за спины. */
  private slice(c: Chunk, list: Mesh[], p: Vector3, shadowBox: Frustum): void {
    for (const m of list) c.slices.get(m)?.show(this.frustum, p, this.circle, m.castShadow && this.q.shadowMapSize ? shadowBox : null);
  }

  /** Глубина воды под стопой: 0 — сухо, 1 — лужа. */
  waterAt(x: number, z: number): number {
    const w = this.def.water;
    if (!this.water) return 0;
    const u = Math.floor((x - w.rect[0]) * w.rect[2] * w.dims[0]), v = Math.floor((z - w.rect[1]) * w.rect[3] * w.dims[1]);
    if (u < 0 || v < 0 || u >= w.dims[0] || v >= w.dims[1]) return 0;
    return this.water[v * w.dims[0] + u]! / 255;
  }

  /** Уровень лужи, которая сейчас важнее всего для взгляда, и насколько она близко: 0 — отражение не нужно. */
  waterPlane(x: number, z: number, f: Vector3, reach: number): { y: number; near: number } {
    let y = 0, best = 1e9;
    for (const [px, py, pz] of this.def.water.planes) {
      const dx = px - x, dz = pz - z, d = Math.hypot(dx, dz);
      const ahead = d < 3.5 || (dx * f.x + dz * f.z) / d > 0.25;
      const cost = ahead ? d : 100 + d;
      if (cost < best) { best = cost; y = py; }
    }
    return { y, near: Math.min(1, Math.max(0, (reach - best) / 4)) };
  }

  /** Запечённая тень солнца снимается со всего квартала, даже если сейчас виден лишь круг. */
  showAll(): void { for (const c of this.chunks) if (c.root && !c.detail) c.root.visible = true; }

  get cells(): string { return `${this.chunksLoaded}/${this.chunks.length}`; }
}
