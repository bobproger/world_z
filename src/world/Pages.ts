import type { WebGLRenderer } from 'three';
import { ArrayTexture, levelBytes } from '../render/ArrayTexture';

const chain = (n: number, k: number): number => { let s = 0; for (let l = 0; l < k; l++) s += levelBytes(n >> l); return s; };
const NEAR_A = chain(1024, 8), NEAR_B = chain(512, 7), FAR_A = chain(256, 6), FAR_B = chain(128, 5);

interface Job { page: number; layer: number; data: Uint8Array; step: number }

/**
 * Страницы земли и стен. Уменьшенные копии всех страниц лежат в памяти всегда, полные — только рядом с игроком.
 * Уменьшенная копия — это те же уровни той же картинки, поэтому момент подмены не виден.
 */
export class Pages {
  readonly nearA: ArrayTexture;
  readonly nearB: ArrayTexture;
  readonly farA: ArrayTexture;
  readonly farB: ArrayTexture;
  /** Слой полной страницы или −1. */
  readonly layer: Int16Array;
  loading = 0;
  /** Сколько нужных страниц ещё не видно на экране полными. */
  missing = 0;
  resident = 0;
  failed = 0;
  private owner: Int32Array;
  private queue: Job[] = [];
  private busy = new Set<number>();
  private readonly count: number;

  constructor(r: WebGLRenderer, private ground: number, walls: number, private groundLayers: number, wallLayers: number, aniso: number, private fetchPage: (page: number) => Promise<ArrayBuffer>) {
    this.count = ground + walls;
    this.nearA = new ArrayTexture(r, 1024, 8, groundLayers + wallLayers, { codec: 'srgb', aniso });
    this.nearB = new ArrayTexture(r, 512, 7, groundLayers, { aniso: Math.min(2, aniso) });
    this.farA = new ArrayTexture(r, 256, 6, this.count, { codec: 'srgb', aniso });
    this.farB = new ArrayTexture(r, 128, 5, ground, { aniso: 2 });
    this.layer = new Int16Array(this.count).fill(-1);
    this.owner = new Int32Array(groundLayers + wallLayers).fill(-1);
  }

  get bytes(): number { return this.nearA.bytes + this.nearB.bytes + this.farA.bytes + this.farB.bytes; }

  setFar(data: Uint8Array): void {
    for (let p = 0; p < this.count; p++) this.farA.upload(p, data.subarray(p * FAR_A, (p + 1) * FAR_A));
    const o = this.count * FAR_A;
    for (let p = 0; p < this.ground; p++) this.farB.upload(p, data.subarray(o + p * FAR_B, o + (p + 1) * FAR_B));
  }

  /** После потери контекста видеопамять пуста: дальние копии зальёт World.restore, ближние догрузятся сами. */
  restore(): void {
    for (const t of [this.nearA, this.nearB, this.farA, this.farB]) t.create();
    this.layer.fill(-1); this.owner.fill(-1); this.queue.length = 0; this.busy.clear(); this.resident = 0;
  }

  /** Список нужных страниц, самые важные впереди. Лишние слои освобождаются, только когда место понадобилось. */
  want(pages: number[]): void {
    const keep = new Set<number>(), room = [this.groundLayers, this.owner.length - this.groundLayers]; let started = this.busy.size;
    this.missing = 0;
    for (const p of pages) { const k = p < this.ground ? 0 : 1; if (room[k]!-- > 0) { keep.add(p); if (this.layer[p]! < 0) this.missing++; } }
    for (const p of pages) {
      if (started >= 3) break;
      if (!keep.has(p) || this.layer[p]! >= 0 || this.busy.has(p)) continue;
      const g = p < this.ground, from = g ? 0 : this.groundLayers, to = g ? this.groundLayers : this.owner.length;
      let slot = -1;
      for (let i = from; i < to && slot < 0; i++) if (this.owner[i]! < 0) slot = i;
      for (let i = from; i < to && slot < 0; i++) if (!keep.has(this.owner[i]!)) slot = i;
      if (slot < 0) continue;
      const old = this.owner[slot]!;
      if (old >= 0) { if (this.layer[old]! >= 0) this.resident--; this.layer[old] = -1; }
      this.owner[slot] = p; this.busy.add(p); started++;
      this.fetchPage(p).then((b) => { if (this.owner[slot] === p) this.queue.push({ page: p, layer: slot, data: new Uint8Array(b), step: 0 }); else this.busy.delete(p); })
        .catch(() => { this.busy.delete(p); if (this.owner[slot] === p) this.owner[slot] = -1; this.failed++; });
    }
    this.loading = this.busy.size;
  }

  /** Не больше одной порции за кадр: самая крупная — 460 КБ, рывка не даёт. */
  pump(all = false): void {
    do {
      const j = this.queue[0];
      if (!j) return;
      const g = j.page < this.ground, L0 = levelBytes(1024);
      if (j.step === 0) this.nearA.uploadLevels(j.layer, j.data.subarray(0, L0), 0, 1);
      else {
        this.nearA.uploadLevels(j.layer, j.data.subarray(L0, NEAR_A), 1, 8);
        if (g) this.nearB.uploadLevels(j.layer, j.data.subarray(NEAR_A, NEAR_A + NEAR_B), 0, 7);
      }
      if (++j.step === 2) { this.queue.shift(); this.busy.delete(j.page); this.layer[j.page] = j.layer; this.resident++; }
    } while (all);
  }

  get idle(): boolean { return !this.busy.size && !this.queue.length && !this.missing; }
}
