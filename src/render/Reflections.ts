import { LinearFilter, LinearMipmapLinearFilter, PerspectiveCamera, RGBAFormat, UnsignedByteType, Vector2, Vector3, Vector4, WebGLRenderTarget, type IUniform, type Scene, type WebGLRenderer } from 'three';

/**
 * Отражение в лужах: та же камера, а перевёрнут мир (в вершинных шейдерах, MIRROR). Поэтому отражение лежит в той же точке экрана,
 * и на пиксель лужи нужна одна выборка. Размытие для сырого асфальта берётся из уменьшенных уровней.
 */
export class PlanarReflection {
  private rt: WebGLRenderTarget;
  private planeY = 0;
  private v = new Vector3();
  snap = true;

  constructor(private scale: number, private u: Record<string, IUniform>) {
    this.rt = new WebGLRenderTarget(16, 16, { type: UnsignedByteType, format: RGBAFormat, generateMipmaps: true, minFilter: LinearMipmapLinearFilter, magFilter: LinearFilter, samples: 0 });
    u['uReflect']!.value = this.rt.texture;
  }

  resize(w: number, h: number): void { this.rt.setSize(Math.max(64, Math.round(w * this.scale)), Math.max(64, Math.round(h * this.scale))); }

  /** Между соседними лужами уровень плывёт плавно, после переноса игрока встаёт сразу. */
  level(y: number): number {
    this.planeY = Math.abs(y - this.planeY) > 0.25 || this.snap ? y : this.planeY + (y - this.planeY) * 0.12;
    this.snap = false; this.u['uMirrorY']!.value = this.planeY;
    return this.planeY;
  }

  /** Направления «вправо» и «вперёд» по земле: ими наклон ряби переводится в сдвиг по экрану. */
  axes(cam: PerspectiveCamera, w: number, h: number): void {
    cam.getWorldDirection(this.v);
    const l = Math.hypot(this.v.x, this.v.z) || 1, x = this.v.x / l, z = this.v.z / l;
    (this.u['uAxes']!.value as Vector4).set(-z, x, x, z); (this.u['uInvRes']!.value as Vector2).set(1 / w, 1 / h);
  }

  render(r: WebGLRenderer, scene: Scene, cam: PerspectiveCamera): void {
    r.setRenderTarget(this.rt); r.clear(); r.render(scene, cam); r.setRenderTarget(null);
  }
}
