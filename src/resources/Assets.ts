export class AssetError extends Error { constructor(readonly url: string, cause: unknown) { super(`Не удалось загрузить ${url}: ${cause instanceof Error ? cause.message : String(cause)}`); } }

/** Загрузка с реальным прогрессом, повтором при сбое. */
export class Assets {
  onProgress: ((fraction: number, url: string) => void) | null = null;
  private done = 0;
  private total = 0;
  private from = 0;
  private to = 1;
  private best = 0;

  constructor(private base: string) {}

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

  /** Подгрузка на ходу: без полосы загрузки, но тоже с повтором. */
  async raw(url: string): Promise<ArrayBuffer> {
    for (let attempt = 0; ; attempt++) {
      try { const r = await fetch(this.base + url); if (!r.ok) throw new Error(`HTTP ${r.status}`); return await r.arrayBuffer(); }
      catch (e) { if (attempt >= 2) throw new AssetError(url, e); await new Promise((r) => setTimeout(r, 200 * (attempt + 1))); }
    }
  }
}
