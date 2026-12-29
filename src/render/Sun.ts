import { DirectionalLight, Matrix4, PerspectiveCamera, Scene, Vector3, Vector4, WebGLRenderTarget, type Frustum, type WebGLRenderer } from 'three';
import type { LightUniforms } from '../materials/lighting';
import type { QualityProfile } from '../perf/Quality';
import { LAYER } from './layers';

/** Солнце: одна статическая карта глубины на весь квартал и ближний каскад, который следует за игроком. */
export class Sun {
  readonly light: DirectionalLight;
  readonly dir = new Vector3();
  private still: DirectionalLight | null = null;
  private frame = 0;
  private stepSize = 0.25;

  constructor(private scene: Scene, private u: LightUniforms, dir: Vector3, color: number, intensity: number) {
    this.dir.copy(dir).normalize();
    this.light = new DirectionalLight(color, intensity);
    this.light.shadow.camera.layers.set(LAYER.NEAR_SHADOW);
    this.light.shadow.autoUpdate = false;
    this.light.layers.enable(LAYER.REFLECT);
    this.place(this.light, new Vector3(), 60);
    scene.add(this.light, this.light.target);
    u.uSunDir.value.copy(this.dir);
  }

  /** Рисует глубину всего квартала. Повторяется только после потери контекста или смены профиля. */
  bakeStatic(r: WebGLRenderer, min: Vector3, max: Vector3, size: number): void {
    this.still?.dispose();
    const l = new DirectionalLight(0xffffff, 0);
    l.castShadow = true;
    const c = new Vector3().addVectors(min, max).multiplyScalar(0.5);
    this.place(l, c, 140);
    // Обтягиваем коробку квартала в пространстве солнца, чтобы не терять разрешение.
    const cam = l.shadow.camera;
    const view = new Matrix4().lookAt(l.position, c, new Vector3(0, 1, 0)).setPosition(l.position).invert();
    let x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
    for (let i = 0; i < 8; i++) {
      const p = new Vector3(i & 1 ? max.x : min.x, i & 2 ? max.y : min.y, i & 4 ? max.z : min.z).applyMatrix4(view);
      x0 = Math.min(x0, p.x); x1 = Math.max(x1, p.x); y0 = Math.min(y0, p.y); y1 = Math.max(y1, p.y);
    }
    cam.left = x0; cam.right = x1; cam.bottom = y0; cam.top = y1; cam.near = 1; cam.far = 300;
    cam.layers.set(LAYER.SUN_STATIC);
    cam.updateProjectionMatrix();
    l.shadow.mapSize.set(size, size);
    this.scene.add(l, l.target);
    const rt = new WebGLRenderTarget(1, 1), dummy = new PerspectiveCamera(1, 1, 0.1, 0.2);
    // Свет участвует в проходе, только если его слой виден камере; слой 31 больше никто не использует.
    dummy.layers.set(31); l.layers.set(31);
    r.shadowMap.needsUpdate = true;
    r.setRenderTarget(rt);
    r.render(this.scene, dummy);
    r.setRenderTarget(null);
    rt.dispose();
    this.scene.remove(l, l.target);
    this.still = l;
    this.u.uSunMap.value = l.shadow.map!.depthTexture;
    this.u.uSunMatrix.value.copy(l.shadow.matrix);
    const texel = Math.max(x1 - x0, y1 - y0) / size;
    this.u.uSunParams.value = new Vector4(1 / size, 0.045 / 299, texel * 1.4, Math.max(1.1, 0.055 / texel));
  }

  /** Радиус подробной тени, м. */
  setRadius(q: QualityProfile, radius: number): void { if (q.shadowMapSize && Math.abs(radius - this.u.uNear.value.z) > 0.5) this.setQuality({ ...q, shadowRadius: radius }); }

  setQuality(q: QualityProfile): void {
    const on = q.shadowMapSize > 0, s = this.light.shadow;
    if (s.map && s.mapSize.x !== q.shadowMapSize) { s.map.dispose(); s.map = null; }
    this.light.castShadow = on;
    this.u.uNear.value.w = on ? 1 : 0;
    this.u.uNear.value.z = Math.max(1, q.shadowRadius);
    if (!on) return;
    s.mapSize.set(q.shadowMapSize, q.shadowMapSize);
    const R = q.shadowRadius, c = s.camera;
    c.left = c.bottom = -R; c.right = c.top = R; c.near = 1; c.far = 120;
    c.updateProjectionMatrix();
    s.bias = -0.0004; s.normalBias = 0.025;
    s.radius = Math.max(1.2, (0.035 * q.shadowMapSize) / (2 * R));
    this.stepSize = ((2 * R) / q.shadowMapSize) * 8;
    s.needsUpdate = true;
  }

  follow(p: Vector3, fwd: Vector3, everyN: number): void {
    if (!this.light.castShadow) return;
    if (this.frame++ % Math.max(1, everyN) !== 0) return;
    const R = this.u.uNear.value.z;
    // Центр сдвинут вперёд и привязан к сетке: край тени не дрожит при ходьбе.
    const x = Math.round((p.x + fwd.x * R * 0.45) / this.stepSize) * this.stepSize;
    const z = Math.round((p.z + fwd.z * R * 0.45) / this.stepSize) * this.stepSize;
    this.place(this.light, new Vector3(x, 0, z), 60);
    this.u.uNear.value.x = x; this.u.uNear.value.y = z;
    this.light.shadow.updateMatrices(this.light);
    this.light.shadow.needsUpdate = true;
  }

  /** Объём, предметы из которого бросают подробную тень. */
  get box(): Frustum { return this.light.shadow.getFrustum(); }

  private place(l: DirectionalLight, at: Vector3, dist: number): void {
    l.target.position.copy(at);
    l.position.copy(at).addScaledVector(this.dir, dist);
    l.updateMatrixWorld(); l.target.updateMatrixWorld();
  }
}
