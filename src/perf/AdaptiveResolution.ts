import { clamp } from '../core/math';
import type { QualityProfile } from './Quality';

/** Плавно подбирает внутреннее разрешение: небольшой шаг, не чаще раза в 1,5 с. */
export class AdaptiveResolution {
  scale = 1;
  enabled = true;
  /** Выше единицы разрешаем, только когда профиль уже выбран: лишняя скорость идёт в чёткость. */
  settled = false;
  private ema = 0;
  private since = 0;

  constructor(private onScale: (s: number) => void) {}

  get averageMs(): number { return this.ema; }

  reset(): void { this.scale = 1; this.ema = 0; this.since = 0; this.onScale(1); }

  update(frameMs: number, profile: QualityProfile): void {
    if (frameMs > 250) return; // сворачивание или разовая загрузка, не показатель
    this.ema = this.ema === 0 ? frameMs : this.ema * 0.94 + frameMs * 0.06;
    this.since += frameMs;
    if (!this.enabled || this.since < 1500) return;
    let next = this.scale;
    if (this.ema > profile.targetMs * 1.08) next -= this.ema > profile.targetMs * 1.5 ? 0.1 : 0.05;
    else if (this.ema < profile.targetMs * 0.85) next += 0.05;
    next = clamp(Math.round(next * 20) / 20, profile.minScale, this.settled ? profile.maxScale : 1);
    if (next !== this.scale) { this.scale = next; this.onScale(next); }
    this.since = 0;
  }
}
