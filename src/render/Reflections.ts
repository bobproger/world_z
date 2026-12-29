import { DataTexture, Matrix4, PerspectiveCamera, Plane, Vector3, Vector4, WebGLRenderTarget, HalfFloatType, LinearMipmapLinearFilter, NoToneMapping, type IUniform, type Scene, type WebGLRenderer } from 'three';
import { LAYER } from './layers';

/** Отражение квартала в лужах: зеркальная камера видит только упрощённые модели. */
export class PlanarReflection {
  readonly uniforms: Record<string, IUniform>;
  private rt: WebGLRenderTarget;
  private cam = new PerspectiveCamera();
  private matrix = new Matrix4();
  private planeY = 0;
  snap = true;
  private v = new Vector3();
  private clip = new Vector4();
  private q = new Vector4();
  private plane = new Plane();
  private blank = new DataTexture(new Uint8Array([90, 100, 115, 255]), 1, 1);

  constructor(private scale: number, private peak: IUniform<number>) {
    this.rt = new WebGLRenderTarget(16, 16, { type: HalfFloatType, generateMipmaps: true, minFilter: LinearMipmapLinearFilter, samples: 4 });
    this.uniforms = { uReflect: { value: this.rt.texture }, uReflectMatrix: { value: this.matrix }, uReflectLod: { value: 4.2 }, uReflectOn: { value: 1 } };
    this.blank.needsUpdate = true;
    this.cam.layers.set(LAYER.REFLECT);
  }

  setScale(s: number): void { this.scale = s; }
  resize(w: number, h: number): void {
    const s = Math.max(0.05, this.scale);
    this.rt.setSize(Math.max(64, Math.round(w * s)), Math.max(64, Math.round(h * s)));
  }

  render(r: WebGLRenderer, scene: Scene, main: PerspectiveCamera, y: number, near: number): void {
    this.uniforms['uReflectOn']!.value = near;
    if (near <= 0) { this.snap = true; return; } // луж рядом нет: хватает отражения неба
    // Между соседними лужами уровень плывёт плавно, после переноса игрока встаёт сразу.
    this.planeY = Math.abs(y - this.planeY) > 0.25 || this.snap ? y : this.planeY + (y - this.planeY) * 0.12;
    this.snap = false;
    const c = this.cam, Y = this.planeY;
    c.fov = main.fov; c.aspect = main.aspect; c.near = main.near; c.far = main.far;
    c.position.set(main.position.x, 2 * Y - main.position.y, main.position.z);
    main.getWorldDirection(this.v);
    this.v.y *= -1;
    c.up.set(0, 1, 0);
    c.lookAt(c.position.x + this.v.x, c.position.y + this.v.y, c.position.z + this.v.z);
    c.updateMatrixWorld();
    c.updateProjectionMatrix();
    // Точка мира проецируется зеркальной камерой в то же место, что и её отражение.
    this.matrix.set(0.5, 0, 0, 0.5, 0, 0.5, 0, 0.5, 0, 0, 0.5, 0.5, 0, 0, 0, 1);
    this.matrix.multiply(c.projectionMatrix).multiply(c.matrixWorldInverse);
    // Косая ближняя плоскость отсекает всё, что ниже воды.
    this.plane.set(this.v.set(0, 1, 0), -Y + 0.02).applyMatrix4(c.matrixWorldInverse);
    this.clip.set(this.plane.normal.x, this.plane.normal.y, this.plane.normal.z, this.plane.constant);
    const p = c.projectionMatrix.elements;
    this.q.set((Math.sign(this.clip.x) + p[8]!) / p[0]!, (Math.sign(this.clip.y) + p[9]!) / p[5]!, -1, (1 + p[10]!) / p[14]!);
    this.clip.multiplyScalar(2 / this.clip.dot(this.q));
    p[2] = this.clip.x; p[6] = this.clip.y; p[10] = this.clip.z + 1; p[14] = this.clip.w;
    c.projectionMatrixInverse.copy(c.projectionMatrix).invert();

    const rt = r.getRenderTarget(), tm = r.toneMapping, au = r.shadowMap.autoUpdate;
    r.shadowMap.autoUpdate = false;
    r.toneMapping = NoToneMapping;
    // Сама лужа тоже попадает в кадр: читать карту, в которую рисуем, нельзя.
    this.uniforms['uReflect']!.value = this.blank;
    // Отражение мельче экрана: солнечный блик в одну точку, в сотни раз ярче соседей, раздулся бы в белый квадрат.
    const peak = this.peak.value;
    this.peak.value = 2;
    r.setRenderTarget(this.rt);
    r.clear();
    r.render(scene, c);
    this.peak.value = peak;
    r.setRenderTarget(rt);
    this.uniforms['uReflect']!.value = this.rt.texture;
    r.toneMapping = tm;
    r.shadowMap.autoUpdate = au;
  }
  dispose(): void { this.rt.dispose(); }
}
