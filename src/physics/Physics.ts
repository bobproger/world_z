import RAPIER from '@dimforge/rapier3d-compat';

/** Типы поверхностей. Порядок общий с инструментами сборки мира (tools/world). */
export const SURFACES = ['asphalt', 'concrete', 'soil', 'gravel', 'grass', 'metal', 'stairs'] as const;
export type Surface = (typeof SURFACES)[number];

export interface ColliderSet {
  boxes: Array<{ p: [number, number, number]; h: [number, number, number]; q?: [number, number, number, number]; s?: number }>;
  cylinders: Array<{ p: [number, number, number]; r: number; h: number; s?: number }>;
  meshes: Array<{ v: Float32Array; i: Uint32Array; s: number }>;
}

export class Physics {
  static readonly STEP = 1 / 60;
  readonly world: RAPIER.World;
  private surface = new Map<number, Surface>();

  static async create(): Promise<Physics> { await RAPIER.init(); return new Physics(); }

  private constructor() {
    this.world = new RAPIER.World({ x: 0, y: -9.81, z: 0 });
    this.world.timestep = Physics.STEP;
  }

  get rapier(): typeof RAPIER { return RAPIER; }

  add(set: ColliderSet): void {
    const reg = (d: RAPIER.ColliderDesc, s = 1): void => {
      this.surface.set(this.world.createCollider(d.setFriction(0.9)).handle, SURFACES[s] ?? 'concrete');
    };
    for (const b of set.boxes) {
      const d = RAPIER.ColliderDesc.cuboid(...b.h).setTranslation(...b.p);
      if (b.q) d.setRotation({ x: b.q[0], y: b.q[1], z: b.q[2], w: b.q[3] });
      reg(d, b.s);
    }
    for (const c of set.cylinders) reg(RAPIER.ColliderDesc.cylinder(c.h / 2, c.r).setTranslation(...c.p), c.s);
    for (const m of set.meshes) reg(RAPIER.ColliderDesc.trimesh(m.v, m.i, RAPIER.TriMeshFlags.FIX_INTERNAL_EDGES), m.s);
    this.world.step(); // строит структуру поиска до первого запроса
  }

  surfaceOf(handle: number): Surface { return this.surface.get(handle) ?? 'concrete'; }

  /** Есть ли крупная преграда между двумя точками — для приглушения звука. */
  blocked(a: { x: number; y: number; z: number }, b: { x: number; y: number; z: number }, exclude?: RAPIER.Collider): boolean {
    const d = { x: b.x - a.x, y: b.y - a.y, z: b.z - a.z };
    const len = Math.hypot(d.x, d.y, d.z);
    if (len < 0.4) return false;
    const ray = new RAPIER.Ray(a, { x: d.x / len, y: d.y / len, z: d.z / len });
    return this.world.castRay(ray, len - 0.35, true, undefined, undefined, exclude) !== null;
  }
}
