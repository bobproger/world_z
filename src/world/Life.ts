import { BufferAttribute, BufferGeometry, DoubleSide, DynamicDrawUsage, Euler, GLSL3, InstancedMesh, Matrix4, Quaternion, RawShaderMaterial, Vector3, type IUniform, type Scene } from 'three';
import { FRAG, VERT } from '../materials/glsl';

/** Дерево: x, z, высота кроны, радиус. */
export interface Crown { x: number; z: number; top: number; r: number; ground: number }
/** Капёж: x, верх, z, низ. */
export type Drip = [number, number, number, number];

/** Лопасти вентиляторов кондиционеров: общая модель и места [x, y, z, поворот]. */
export interface Fans { v: number[]; i: number[]; at: number[][] }

/** Небольшие живые движения: листья падают, птицы кружат над крышами, с козырьков капает, крутятся вентиляторы. */
export class Life {
  private leaves: InstancedMesh;
  private leaf: Array<{ p: Vector3; v: number; ph: number; rest: number; floor: number }> = [];
  private birds: InstancedMesh;
  private drops: InstancedMesh | null = null;
  private fans: InstancedMesh;
  private t = 0;
  private m = new Matrix4();
  private q = new Quaternion();
  private e = new Euler();
  private p = new Vector3();
  private s = new Vector3();

  constructor(scene: Scene, private crowns: Crown[], private drips: Drip[], private fan: Fans, private u: Record<string, IUniform>) {
    const n = crowns.length ? 34 : 0;
    this.leaves = this.add(scene, leafGeometry(), LEAF_V, LEAF_F, Math.max(1, n));
    this.leaves.visible = n > 0;
    for (let i = 0; i < n; i++) this.leaf.push({ p: new Vector3(0, -99, 0), v: 1, ph: i * 1.7, rest: Math.random() * 14, floor: 0 });
    this.birds = this.add(scene, birdGeometry(), BIRD_V, FLAT('0.008, 0.008, 0.010'), 11);
    if (drips.length) this.drops = this.add(scene, dropGeometry(), MOVE_V, FLAT('0.55, 0.60, 0.66'), Math.min(48, drips.length * 2));
    const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(fan.v), 3)); g.setIndex(fan.i);
    this.fans = this.add(scene, g, MOVE_V, FLAT('0.045, 0.045, 0.045'), Math.max(1, fan.at.length));
  }

  private add(scene: Scene, g: BufferGeometry, vert: string, frag: string, n: number): InstancedMesh {
    const im = new InstancedMesh(g, new RawShaderMaterial({ glslVersion: GLSL3, vertexShader: VERT + vert, fragmentShader: FRAG + frag, uniforms: this.u, side: DoubleSide }), n);
    im.frustumCulled = false; im.matrixAutoUpdate = false; im.renderOrder = 1.5;
    im.instanceMatrix.setUsage(DynamicDrawUsage);
    scene.add(im);
    return im;
  }

  update(dt: number, cam: Vector3): void {
    this.t += dt;
    this.fall(this.leaves, dt, cam);
    this.fly(this.birds);
    if (this.drops) this.drip(this.drops, cam);
    this.spin(this.fans, cam);
  }

  private spin(im: InstancedMesh, cam: Vector3): void {
    let n = 0;
    this.fan.at.forEach(([x, y, z, yaw], i) => {
      if (Math.hypot(x! - cam.x, z! - cam.z) > 26) return;           // дальше лопасти за решёткой не различить
      const on = (i * 0.618) % 1 < 0.45 ? this.t * (9 + (i % 5)) : i;
      this.e.set(0, yaw!, on, 'YXZ');
      im.setMatrixAt(n++, this.m.compose(this.p.set(x!, y!, z!), this.q.setFromEuler(this.e), this.s.setScalar(1)));
    });
    im.count = Math.max(1, n); im.visible = n > 0; im.instanceMatrix.needsUpdate = true;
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

/** Восемь точек настоящего контура листа берутся из той же таблицы, что у крон. */
function leafGeometry(): BufferGeometry {
  const g = new BufferGeometry(); g.setIndex([0, 1, 2, 0, 2, 4, 2, 3, 4, 0, 6, 7, 0, 4, 6, 4, 5, 6]); return g;
}

const MOVE_V = /* glsl */ `
in vec3 position;
in mat4 instanceMatrix;
out mediump float vHaze;
void main() { vec4 w = instanceMatrix * vec4(position, 1.0); vHaze = haze(w.xyz); gl_Position = project(w.xyz); }`;
const FLAT = (c: string): string => /* glsl */ `
in mediump float vHaze;
void main() { outColor = vec4(develop(mix(vec3(${c}), uHaze, vHaze)), 1.0); }`;
const BIRD_V = /* glsl */ `
in vec3 position;
in mat4 instanceMatrix;
out mediump float vHaze;
void main() {
  vec3 p = position;
  float ph = float(gl_InstanceID) * 1.9, glide = smoothstep(-0.1, 0.5, sin(uTime * 0.7 + ph)), a = abs(p.x), f = sin(uTime * 17.0 + ph) * glide + 0.18;
  p.y += f * (a * 0.75 + max(0.0, a - 0.16) * 0.9);
  vec4 w = instanceMatrix * vec4(p, 1.0); vHaze = haze(w.xyz); gl_Position = project(w.xyz);
}`;
const LEAF_V = /* glsl */ `
in mat4 instanceMatrix;
uniform sampler2D uShape;
out highp vec2 vUv;
out mediump float vLit;
void main() {
  vec4 s = texelFetch(uShape, ivec2(gl_VertexID & 7, (gl_InstanceID * 5) % 32), 0);
  vec4 w = instanceMatrix * vec4(s.z * 0.06, (abs(s.z) * 0.25 - 0.14 * s.w * s.w) * 0.06, (s.w - 0.5) * 0.06, 1.0);
  vUv = s.xy; vLit = 0.7 + 0.5 * abs(instanceMatrix[1].y);
  gl_Position = project(w.xyz);
}`;
const LEAF_F = /* glsl */ `
in highp vec2 vUv;
in mediump float vLit;
uniform sampler2DArray uAtlas;
void main() { outColor = vec4(develop(texture(uAtlas, vec3(vUv, 0.0)).rgb * vec3(1.7, 1.25, 0.6) * vLit), 1.0); }`;
