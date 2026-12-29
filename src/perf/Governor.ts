import { clamp } from '../core/math';
import type { QualityProfile } from './Quality';

/**
 * Держит время кадра. Уровень 1 — всё включено, 0 — предел экономии. Сначала редеет даль и реже обновляется отражение,
 * потом падает внутреннее разрешение; то, что ближе десяти метров, регулятор не трогает.
 */
export class Governor {
  level = 1;
  enabled = true;
  /** Выше обычного разрешения поднимаемся, только когда профиль уже выбран: лишняя скорость идёт в чёткость. */
  settled = false;
  bonus = 0;
  private ema = 0;
  private since = 0;
  private lastScale = 1;

  constructor(private q: QualityProfile, private onScale: (s: number) => void) {}

  get averageMs(): number { return this.ema; }
  /** Первая половина хода — даль, вторая — разрешение. */
  get detail(): number { return 1 - (1 - this.q.minDetail) * clamp((1 - this.level) * 2, 0, 1); }
  get scale(): number { return this.level < 0.5 ? 1 - (1 - this.q.minScale) * (0.5 - this.level) * 2 : 1 + this.bonus; }
  /** Во сколько раз реже обновлять отражение. */
  get mirrorSkip(): number { return this.level < 0.25 ? 3 : this.level < 0.6 ? 2 : 1; }

  /** ms — время между кадрами, work — сколько из него занимала работа (по таймеру видеокарты и процессора), если известно. */
  update(ms: number, work: number): void {
    if (ms > 250) return; // сворачивание или разовая загрузка, не показатель
    this.ema = this.ema === 0 ? ms : this.ema * 0.93 + ms * 0.07;
    this.since += ms;
    if (!this.enabled || this.since < 700) return;
    this.since = 0;
    const load = this.ema / this.q.targetMs, spare = work > 0 ? work / this.q.targetMs : load;
    if (load > 1.05) { this.bonus = Math.max(0, this.bonus - 0.1); if (this.bonus === 0) this.level = clamp(this.level - (load > 1.4 ? 0.16 : 0.06), 0, 1); }
    // Экран с частотой 60 Гц не покажет запас, если смотреть только на интервал: сверяемся с самой работой.
    else if (Math.min(load, spare) < 0.82) {
      if (this.level < 1) this.level = clamp(this.level + 0.03, 0, 1);
      else if (this.settled) this.bonus = clamp(this.bonus + 0.05, 0, this.q.maxScale - 1);
    }
    const s = Math.round(this.scale * 20) / 20;
    if (s !== this.lastScale) { this.lastScale = s; this.onScale(s); }
  }
}
