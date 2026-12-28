import {
  Data3DTexture, LinearFilter, LinearSRGBColorSpace, NoColorSpace, RGBAFormat, RepeatWrapping, ClampToEdgeWrapping, SRGBColorSpace, UnsignedByteType,
  EquirectangularReflectionMapping, type BufferGeometry, type Object3D, type Texture, type WebGLRenderer,
} from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { KTX2Loader } from 'three/examples/jsm/loaders/KTX2Loader.js';
import { HDRLoader } from 'three/examples/jsm/loaders/HDRLoader.js';
import { MeshoptDecoder } from 'three/examples/jsm/libs/meshopt_decoder.module.js';

export class AssetError extends Error { constructor(readonly url: string, cause: unknown) { super(`Не удалось загрузить ${url}: ${cause instanceof Error ? cause.message : String(cause)}`); } }

/** Загрузка с реальным прогрессом, повтором при сбое и учётом памяти. */
export class Assets {
  onProgress: ((fraction: number, url: string) => void) | null = null;
  bytes = 0;
  private done = 0;
  private total = 0;
  private from = 0;
  private to = 1;
  private best = 0;
  private gltf = new GLTFLoader();
  private ktx = new KTX2Loader();
  private hdr = new HDRLoader();

  constructor(private base: string, renderer: WebGLRenderer) {
    this.ktx.setTranscoderPath('./basis/').detectSupport(renderer).setWorkerLimit(2);
    this.gltf.setMeshoptDecoder(MeshoptDecoder);
  }

  /** Этап загрузки занимает свою часть полосы: список файлов следующего этапа заранее не известен, а назад полоса ходить не должна. */
  stage(from: number, to: number): void { this.from = from; this.to = to; this.done = this.total = 0; }

  private report(url: string): void {
    this.best = Math.max(this.best, this.from + ((this.to - this.from) * this.done) / Math.max(1, this.total));
    this.onProgress?.(this.best, url);
  }

  private async track<T>(url: string, run: () => Promise<T>): Promise<T> {
    this.total++;
    for (let attempt = 0; ; attempt++) {
      try {
        const v = await run();
        this.done++; this.report(url);
        return v;
      } catch (e) {
        if (attempt >= 2) { this.done++; throw new AssetError(url, e); }
        await new Promise((r) => setTimeout(r, 250 * (attempt + 1)));
      }
    }
  }

  json<T>(url: string): Promise<T> {
    return this.track(url, async () => { const r = await fetch(this.base + url); if (!r.ok) throw new Error(`HTTP ${r.status}`); return (await r.json()) as T; });
  }
  binary(url: string): Promise<ArrayBuffer> {
    return this.track(url, async () => { const r = await fetch(this.base + url); if (!r.ok) throw new Error(`HTTP ${r.status}`); return r.arrayBuffer(); });
  }

  texture(url: string, o: { srgb?: boolean; repeat?: boolean; anisotropy?: number } = {}): Promise<Texture> {
    return this.track(url, async () => {
      const t = await this.ktx.loadAsync(this.base + url);
      t.colorSpace = o.srgb ? SRGBColorSpace : NoColorSpace;
      t.wrapS = t.wrapT = o.repeat === false ? ClampToEdgeWrapping : RepeatWrapping;
      t.anisotropy = o.anisotropy ?? 4;
      t.needsUpdate = true;
      const mips = (t as unknown as { mipmaps?: Array<{ data?: ArrayBufferView }> }).mipmaps ?? [];
      this.bytes += mips.reduce((a, m) => a + (m.data?.byteLength ?? 0), 0);
      return t;
    });
  }

  sky(url: string): Promise<Texture> {
    return this.track(url, async () => { const t = await this.hdr.loadAsync(this.base + url); t.mapping = EquirectangularReflectionMapping; t.colorSpace = LinearSRGBColorSpace; return t; });
  }

  async volume(url: string, dims: [number, number, number]): Promise<Data3DTexture> {
    const t = new Data3DTexture(new Uint8Array(await this.binary(url)), ...dims);
    t.format = RGBAFormat; t.type = UnsignedByteType; t.minFilter = t.magFilter = LinearFilter; t.unpackAlignment = 1; t.needsUpdate = true;
    this.bytes += dims[0] * dims[1] * dims[2] * 4;
    return t;
  }

  model(url: string): Promise<Object3D> {
    return this.track(url, async () => {
      const g = await this.gltf.loadAsync(this.base + url);
      g.scene.updateMatrixWorld(true);
      g.scene.traverse((o) => {
        const geo = (o as { geometry?: BufferGeometry }).geometry;
        if (!geo) return;
        // Свои атрибуты в glTF обязаны начинаться с подчёркивания; шейдерам нужны обычные имена.
        for (const [from, to] of [['_paint', 'paint'], ['_tint', 'tint']] as const) {
          const a = geo.getAttribute(from);
          if (a) { geo.setAttribute(to, a); geo.deleteAttribute(from); }
        }
        for (const a of Object.values(geo.attributes)) this.bytes += a.array.byteLength;
      });
      return g.scene;
    });
  }
}
