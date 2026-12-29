import { type DataTexture, Mesh, NearestFilter, PerspectiveCamera, RGBAFormat, Scene, UnsignedByteType, Vector3, WebGLRenderTarget, type Object3D, type WebGLRenderer } from 'three';
import { SHOT, type Pass, type Tree, type World } from './World';

/**
 * Съёмка внутри самой игры при сборке ассетов: снимки дальних деревьев и карты окружения для стёкол и машин.
 * В обычном запуске этот модуль не загружается (см. App.start, параметр capture).
 */
export class Capture {
  private scene = new Scene();
  private pass: Pass;
  private cam = new PerspectiveCamera();
  private rts = new Map<string, WebGLRenderTarget>();

  constructor(private r: WebGLRenderer, private world: World) {
    this.pass = world.pass(this.scene, 'CAPTURE');
    const sky = world.scene.children.find((o) => (o as Mesh).renderOrder === 20) as Mesh; // купол рисует тем же шейдером, но в линейном виде
    const m = (sky.material as import('three').RawShaderMaterial).clone(); m.uniforms = (sky.material as import('three').RawShaderMaterial).uniforms;
    m.fragmentShader = '#define CAPTURE\n' + m.fragmentShader;
    const s = new Mesh(sky.geometry, m); s.renderOrder = 20; s.frustumCulled = false; this.scene.add(s); this.sky = s;
  }
  private sky: Object3D;

  private target(w: number, h: number): WebGLRenderTarget {
    const k = `${w}x${h}`; let t = this.rts.get(k);
    if (!t) this.rts.set(k, t = new WebGLRenderTarget(w, h, { format: RGBAFormat, type: UnsignedByteType, minFilter: NearestFilter, magFilter: NearestFilter, samples: 4, generateMipmaps: false }));
    return t;
  }

  private shoot(w: number, h: number): Uint8Array {
    const rt = this.target(w, h), out = new Uint8Array(w * h * 4);
    this.r.setRenderTarget(rt); this.r.setClearColor(0, 0); this.r.clear(); this.r.render(this.scene, this.cam);
    this.r.readRenderTargetPixels(rt, 0, 0, w, h, out); this.r.setRenderTarget(null);
    return out;
  }

  get trees(): Array<{ id: number; bush: boolean }> { return this.world.plantList.map((t) => ({ id: t.id, bush: t.bush })).sort((a, b) => a.id - b.id); }

  /** Породы: у каждой свой снимок со всех сторон, только без наклона и с поворотом вокруг ствола. */
  get variants(): Array<{ id: number; bush: boolean }> { const m = new Map<number, boolean>(); for (const t of this.world.plantList) m.set(t.v.id, t.bush); return [...m].map(([id, bush]) => ({ id, bush })).sort((a, b) => a.id - b.id); }

  /** Все стороны одного дерева на его месте: из этих кадров получаются карты света. */
  tree(id: number, w: number, h: number, sides: number): Uint8Array { return this.around(this.world.plantList.find((x) => x.id === id)!, w, h, sides, 0, false); }

  /** Рисунок породы. Берём дерево, освещённое наполовину: в нём есть и солнечные, и теневые листья. */
  variant(id: number, w: number, h: number, sides: number): Uint8Array {
    const L = ((this.world.uniforms['uTreeLight']!.value as DataTexture).image as unknown as { data: Uint8Array }).data;
    const sun = (t: Tree): number => { let s = 0; for (let i = 0; i < 400; i++) s += L[(t.light + t.v.k + Math.floor((i / 400) * t.v.n)) * 2]!; return Math.abs(s / 400 / 255 - 0.45); };
    const t = this.world.plantList.filter((x) => x.v.id === id).sort((a, b) => sun(a) - sun(b))[0]!;
    return this.around(t, w, h, sides, t.card.yaw * Math.PI * 2, true);
  }

  /** Кадры w×h подряд, цвет — корень из яркости/4, альфа — покрытие. */
  private around(t: Tree, w: number, h: number, sides: number, turn: number, straight: boolean): Uint8Array {
    const c = t.card, from = t.bush ? SHOT.bush : SHOT.tree, K = 3, out = new Uint8Array(w * h * 4 * sides), P = this.pass, u = this.world.uniforms, haze = u['uHazeK']!.value as number;
    u['uHazeK']!.value = 0; this.sky.visible = false;
    for (let k = 0; k < sides; k++) {
      const a = (k / sides) * Math.PI * 2 + turn, eye = SHOT.eye, cam = this.cam;
      cam.position.set(t.x + Math.sin(a) * from, t.y + eye, t.z + Math.cos(a) * from); cam.rotation.set(0, a, 0); cam.updateMatrixWorld();
      const n = 0.5, q = n / from; cam.projectionMatrix.makePerspective(-c.hw * q, c.hw * q, (c.hi - eye) * q, (c.lo - eye) * q, n, 80, this.cam.coordinateSystem);
      cam.projectionMatrixInverse.copy(cam.projectionMatrix).invert(); (u['uCam']!.value as Vector3).copy(cam.position);
      this.world.solo(P, t, straight);
      const px = this.shoot(w * K, h * K);
      for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
        let r = 0, g = 0, b = 0, al = 0;
        for (let j = 0; j < K; j++) for (let i = 0; i < K; i++) {
          const o = (((h - 1 - y) * K + j) * w * K + x * K + i) * 4, A = px[o + 3]! / 255;
          if (A > 0) { const R = px[o]! / 255 / A, G = px[o + 1]! / 255 / A, B = px[o + 2]! / 255 / A; r += R * R * A; g += G * G * A; b += B * B * A; al += A; }
        }
        const o = ((k * h + y) * w + x) * 4;
        if (al > 0) { out[o] = Math.min(255, Math.sqrt(r / al) * 255 + 0.5); out[o + 1] = Math.min(255, Math.sqrt(g / al) * 255 + 0.5); out[o + 2] = Math.min(255, Math.sqrt(b / al) * 255 + 0.5); out[o + 3] = Math.round((al / (K * K)) * 255); }
      }
    }
    u['uHazeK']!.value = haze; this.sky.visible = true;
    return out;
  }

  /** Шесть граней куба n×n вокруг точки: +x, −x, +y, −y, +z, −z. car — машина, которую из кадра убираем. */
  cube(at: [number, number, number], n: number, car: number): Uint8Array {
    const out = new Uint8Array(n * n * 4 * 6), c = this.cam; c.fov = 90; c.aspect = 1; c.near = 0.05; c.far = 420; c.updateProjectionMatrix();
    const dir: Array<[number, number, number, number]> = [[1, 0, 0, 0], [-1, 0, 0, 0], [0, 1, 0, 1], [0, -1, 0, -1], [0, 0, 1, 0], [0, 0, -1, 0]];
    dir.forEach(([x, y, z, v], i) => {
      c.position.set(...at); c.up.set(0, v ? 0 : 1, v); c.lookAt(at[0] + x, at[1] + y, at[2] + z); c.updateMatrixWorld();
      (this.world.uniforms['uCam']!.value as Vector3).copy(c.position);
      this.world.hideCar = car; this.world.update(c, null, this.pass); this.world.hideCar = -1;
      out.set(this.shoot(n, n), i * n * n * 4);
    });
    c.up.set(0, 1, 0);
    return out;
  }
}
