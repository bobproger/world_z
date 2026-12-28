import { BufferAttribute, BufferGeometry, Color, DynamicDrawUsage, InstancedMesh, Matrix4, MeshBasicMaterial, MeshStandardMaterial, Quaternion, Euler, Vector3, type IUniform, type Material, type Scene } from 'three';
import { LAYER } from '../render/layers';

/** Дерево: x, z, высота кроны, радиус. */
export interface Crown { x: number; z: number; top: number; r: number; ground: number }
/** Капёж: x, верх, z, низ. */
export type Drip = [number, number, number, number];

/** Небольшие живые движения: листья падают, птицы кружат над крышами, с козырьков капает. */
export class Life {
  private leaves: InstancedMesh | null = null;
  private leaf: Array<{ p: Vector3; v: number; ph: number; rest: number; floor: number }> = [];
  private birds: InstancedMesh;
  private flap: IUniform<number> = { value: 0 };
  private drops: InstancedMesh | null = null;
  private t = 0;
  private m = new Matrix4();
  private q = new Quaternion();
  private e = new Euler();
  private p = new Vector3();
  private s = new Vector3();

  constructor(scene: Scene, private crowns: Crown[], private drips: Drip[], leaf: { geometry: BufferGeometry; material: Material } | null, density: number) {
    if (leaf && crowns.length) {
      const n = Math.round(34 * density);
      this.leaves = new InstancedMesh(leaf.geometry, leaf.material, n);
      this.setup(this.leaves, scene);
      for (let i = 0; i < n; i++) this.leaf.push({ p: new Vector3(0, -99, 0), v: 1, ph: i * 1.7, rest: Math.random() * 14, floor: 0 });
    }
    this.birds = new InstancedMesh(birdGeometry(), birdMaterial(this.flap), 11);
    this.setup(this.birds, scene);
    if (drips.length) {
      this.drops = new InstancedMesh(dropGeometry(), new MeshStandardMaterial({ color: new Color(0.75, 0.8, 0.86), roughness: 0.05, transparent: true, opacity: 0.55 }), Math.min(48, drips.length * 2));
      this.setup(this.drops, scene);
    }
  }

  private setup(im: InstancedMesh, scene: Scene): void {
    im.frustumCulled = false; im.matrixAutoUpdate = false; im.layers.set(LAYER.MAIN);
    im.instanceMatrix.setUsage(DynamicDrawUsage);
    scene.add(im);
  }

  update(dt: number, cam: Vector3): void {
    this.t += dt;
    this.flap.value = this.t;
    if (this.leaves) this.fall(this.leaves, dt, cam);
    this.fly(this.birds);
    if (this.drops) this.drip(this.drops, cam);
  }

  private fall(im: InstancedMesh, dt: number, cam: Vector3): void {
    this.leaf.forEach((l, i) => {
      if (l.rest > 0) {
        l.rest -= dt;
        if (l.rest <= 0) { // лист срывается с ближней кроны, но не прямо перед глазами
          const near = this.crowns.filter((c) => Math.hypot(c.x - cam.x, c.z - cam.z) < 24);
          const c = near[Math.floor(Math.random() * near.length)];
          if (!c) { l.rest = 2; return; }
          const a = Math.random() * 6.28, r = c.r * Math.sqrt(Math.random());
          l.p.set(c.x + Math.cos(a) * r, c.ground + c.top * (0.45 + 0.4 * Math.random()), c.z + Math.sin(a) * r);
          l.floor = c.ground + 0.03; l.v = 0.55 + 0.5 * Math.random();
        }
      }
      const air = l.p.y > l.floor && l.rest <= 0;
      if (air) {
        const w = this.t * (1.7 + l.v) + l.ph;
        l.p.y -= l.v * (0.75 + 0.5 * Math.sin(w * 2)) * dt;
        l.p.x += (0.32 + 0.55 * Math.sin(w)) * dt; l.p.z += (0.18 + 0.45 * Math.cos(w * 0.83)) * dt;
        if (l.p.y <= l.floor) { l.p.y = l.floor; l.rest = 5 + Math.random() * 16; }
        this.e.set(Math.sin(w) * 0.9, l.ph + w * 0.35, Math.cos(w * 0.9) * 0.8);
      } else this.e.set(0, l.ph, 0);
      im.setMatrixAt(i, this.m.compose(l.p, this.q.setFromEuler(this.e), this.s.setScalar(0.85)));
    });
    im.instanceMatrix.needsUpdate = true;
  }

  private fly(im: InstancedMesh): void {
    for (let i = 0; i < im.count; i++) {
      const g = i < 7 ? 0 : 1, k = i * 0.618; // стая и несколько одиночек
      const w = this.t * (g ? 0.10 : 0.16) + (g ? k * 5 : (i % 7) * 0.09);
      const R = g ? 38 + k * 6 : 30 + 3 * Math.sin(k * 9), cx = g ? 10 : 2, cz = g ? -40 : -8;
      const x = cx + Math.cos(w) * R + 6 * Math.sin(w * 2.3 + k), z = cz + Math.sin(w) * R * 1.35, y = 27 + 5 * Math.sin(w * 1.7 + k * 3) + (i % 3) * 1.6;
      const dx = -Math.sin(w) * R + 13.8 * Math.cos(w * 2.3 + k), dz = Math.cos(w) * R * 1.35;
      this.e.set(0, Math.atan2(dx, dz), 0.35 * Math.sin(w * 3 + k), 'YXZ');
      im.setMatrixAt(i, this.m.compose(this.p.set(x, y, z), this.q.setFromEuler(this.e), this.s.setScalar(g ? 1.25 : 0.8)));
    }
    im.instanceMatrix.needsUpdate = true;
  }

  private drip(im: InstancedMesh, cam: Vector3): void {
    let n = 0;
    for (let i = 0; i < this.drips.length && n < im.instanceMatrix.count; i++) {
      const [x, y0, z, y1] = this.drips[i]!;
      if (Math.hypot(x - cam.x, z - cam.z) > 14) continue;
      const period = 1.1 + ((i * 0.377) % 1) * 3.2, t = (this.t + i * 0.71) % period, y = y0 - 4.905 * t * t;
      if (y < y1) continue;
      const v = 9.81 * t; // быстрая капля вытягивается в штрих, как на снимке с выдержкой 1/250
      im.setMatrixAt(n++, this.m.compose(this.p.set(x, y, z), this.q.identity(), this.s.set(1, 1 + v * 1.1, 1)));
    }
    im.count = Math.max(n, 1); im.visible = n > 0;
    im.instanceMatrix.needsUpdate = true;
  }
}

function dropGeometry(): BufferGeometry {
  const P: number[] = [], I: number[] = [], r = 0.0022;
  P.push(0, 0.0045, 0, 0, -0.0045, 0);
  for (let k = 0; k < 5; k++) P.push(Math.cos(k * 1.2566) * r, 0, Math.sin(k * 1.2566) * r);
  for (let k = 0; k < 5; k++) { const a = 2 + k, b = 2 + ((k + 1) % 5); I.push(0, b, a, 1, a, b); }
  const g = new BufferGeometry();
  g.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); g.setIndex(I); g.computeVertexNormals();
  return g;
}

/** Птица с размахом около 60 см: тело, хвост и крылья из двух звеньев; машет вершинный шейдер. */
function birdGeometry(): BufferGeometry {
  const P = [0, 0, 0.17, 0.035, 0.01, 0.03, -0.035, 0.01, 0.03, 0, 0.035, 0, 0, -0.03, 0.01, 0, 0.005, -0.12, 0.045, 0, -0.2, -0.045, 0, -0.2];
  const I = [0, 1, 3, 0, 3, 2, 0, 4, 1, 0, 2, 4, 1, 5, 3, 3, 5, 2, 1, 4, 5, 2, 5, 4, 5, 6, 7];
  for (const s of [1, -1]) {
    const o = P.length / 3;
    P.push(s * 0.02, 0.012, 0.07, s * 0.02, 0.012, -0.05, s * 0.16, 0.02, 0.095, s * 0.16, 0.015, -0.05, s * 0.32, 0.01, 0.0, s * 0.30, 0.008, -0.05);
    I.push(o, o + 2, o + 3, o, o + 3, o + 1, o + 2, o + 4, o + 5, o + 2, o + 5, o + 3);
  }
  const g = new BufferGeometry();
  g.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); g.setIndex(I);
  return g;
}
function birdMaterial(time: IUniform<number>): MeshBasicMaterial {
  const m = new MeshBasicMaterial({ color: 0x15161a, side: 2 });
  m.onBeforeCompile = (s) => {
    s.uniforms['uFlap'] = time;
    s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>\nuniform float uFlap;').replace('#include <begin_vertex>', `#include <begin_vertex>
      { float ph = float(gl_InstanceID) * 1.9; float glide = smoothstep(-0.1, 0.5, sin(uFlap * 0.7 + ph));
        float a = abs(position.x); float f = sin(uFlap * 17.0 + ph) * glide + 0.18;
        transformed.y += f * (a * 0.75 + max(0.0, a - 0.16) * 0.9); }`);
  };
  return m;
}
