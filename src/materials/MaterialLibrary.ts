import { Color, Vector4, MeshStandardMaterial, type IUniform, type Material, type Mesh, type Texture } from 'three';
import type { Assets } from '../resources/Assets';
import type { QualityProfile } from '../perf/Quality';
import type { Part } from '../world/InstancedLod';
import { createFoliage, type FoliageMaterials, type FoliageSpec } from './foliage';
import { createCarGlass, createWindowGlass } from './glass';
import type { LightUniforms } from './lighting';
import { createSurface, type ScanSet, type SurfaceShared, type SurfaceSpec } from './surface';

/** public/assets/materials.json — создаётся tools/textures. */
export interface MaterialsJson {
  scans: Record<string, { color: string; nrh: string; size: number }>;
  foliage: Record<string, { color: string; normal?: string }>;
  images: Record<string, string>;
  surfaces: Record<string, Omit<SurfaceSpec, 'name' | 'a' | 'b' | 'c' | 'd' | 'mask'> & { a: string; b?: string; c?: string; d?: string }>;
  leaves: Record<string, Omit<FoliageSpec, 'name' | 'color' | 'normal'> & { set: string }>;
}

export class MaterialLibrary {
  readonly shared: SurfaceShared;
  readonly fades = new Map<string, FoliageMaterials>();
  private mats = new Map<string, Material>();
  private depth = new Map<string, Material>();
  /** Где общую сетку газона надо опустить под подробный участок: xz — центр, z — включено, w — на сколько метров. */
  readonly soilSink = new Vector4(0, 0, 0, 0);
  private tex = new Map<string, Promise<Texture>>();
  readonly unknown = new Set<string>();

  constructor(private assets: Assets, private json: MaterialsJson, light: LightUniforms, extra: Record<string, IUniform>, private q: QualityProfile) {
    extra['uGrassEnd'] = { value: q.grassRadius };
    extra['uSoilSink'] = { value: this.soilSink };
    this.shared = { light, extra, sunTaps: q.name === 'low' ? 5 : 9, parallax: q.parallax, detail: q.detailMaps, reflect: q.reflection === 'planar' };
  }

  private load(url: string, srgb: boolean, repeat = true): Promise<Texture> {
    const u = this.q.textureTier === 0 ? url.replace('.ktx2', '.half.ktx2') : url;
    let p = this.tex.get(u);
    if (!p) { p = this.assets.texture(u, { srgb, repeat, anisotropy: this.q.anisotropy }); this.tex.set(u, p); }
    return p;
  }

  /** Загружает только материалы, которые действительно встречаются в мире. */
  async prepare(names: Iterable<string>, masks: { ground: Texture; detail: Texture; walls: Texture }): Promise<void> {
    this.shared.extra['uGroundMask'] = { value: masks.ground };
    this.shared.extra['uDetailMask'] = { value: masks.detail };
    const scan = async (id: string): Promise<ScanSet> => {
      const s = this.json.scans[id];
      if (!s) throw new Error(`Нет скана «${id}» в materials.json`);
      const [color, nrh] = await Promise.all([this.load(s.color, true), this.load(s.nrh, false)]);
      return { color, nrh, size: s.size };
    };
    await Promise.all([...names].map(async (name) => {
      const sf = this.json.surfaces[name], lf = this.json.leaves[name];
      if (sf) {
        const [a, b, c, d] = await Promise.all([scan(sf.a), sf.b ? scan(sf.b) : undefined, sf.c ? scan(sf.c) : undefined, sf.d ? scan(sf.d) : undefined]);
        this.mats.set(name, createSurface({ ...sf, name, a, b, c, d, mask: masks.walls }, this.shared));
      } else if (lf) {
        const set = this.json.foliage[lf.set]!;
        const [color, normal] = await Promise.all([this.load(set.color, true, false), set.normal ? this.load(set.normal, false, false) : undefined]);
        const f = createFoliage({ ...lf, name, color, normal }, this.shared);
        this.mats.set(name, f.main); this.depth.set(name, f.depth); this.fades.set(name, f);
      } else if (name === 'glass_window') this.mats.set(name, createWindowGlass(await this.load(this.json.images['windowDirt']!, false), await this.load(this.json.foliage['broad']!.color, true, false), this.shared, null));
      else if (name === 'glass_car') this.mats.set(name, createCarGlass(this.shared));
      else if (name === 'lamp_on') this.mats.set(name, new MeshStandardMaterial({ name, color: 0xffffff, emissive: new Color(0xeef4ff), emissiveIntensity: 2.2 }));
      else { this.unknown.add(name); this.mats.set(name, new MeshStandardMaterial({ name, color: 0x8a8781, roughness: 0.8 })); }
    }));
  }

  get(name: string): Material { const m = this.mats.get(name); if (!m) throw new Error(`Материал «${name}» не подготовлен`); return m; }
  resolve = (mesh: Mesh): Part => { const n = (mesh.material as Material).name; return { geometry: mesh.geometry, material: this.get(n), depth: this.depth.get(n) }; };
  all(): Material[] { return [...this.mats.values(), ...this.depth.values()]; }
  dispose(): void { for (const m of this.all()) m.dispose(); for (const p of this.tex.values()) void p.then((t) => t.dispose()); this.mats.clear(); this.tex.clear(); }
}
