import { clamp, damp } from '../core/math';

/**
 * Движение головы при ходьбе. Фаза растёт от пройденного расстояния, а не от кадров,
 * поэтому ритм одинаков на 30 и 120 FPS и пропадает, если игрок упёрся в стену.
 */
export class HeadMotion {
  intensity = 1;
  offsetX = 0;
  offsetY = 0;
  roll = 0;
  pitch = 0;
  onStep: ((foot: 0 | 1, speed: number) => void) | null = null;

  private phase = 0; // 1.0 = один шаг
  private weight = 0;
  private lastStep = 0;
  private settle = 0;
  private settleV = 0;
  private prevSpeed = 0;
  private breath = 0;

  /** Длина шага растёт со скоростью: 1,4 м/с даёт примерно 1,9 шага в секунду. */
  static stepLength(speed: number): number { return clamp(0.42 + speed * 0.225, 0.42, 1.05); }

  update(distance: number, speed: number, grounded: boolean, dt: number): void {
    const moving = grounded && speed > 0.12;
    this.weight = damp(this.weight, moving ? clamp(speed / 1.4, 0.35, 1.45) : 0, moving ? 5 : 6.5, dt);
    if (moving) {
      this.phase += distance / HeadMotion.stepLength(speed);
      const n = Math.floor(this.phase);
      if (n !== this.lastStep) { this.lastStep = n; this.onStep?.((n & 1) as 0 | 1, speed); }
    }
    // Лёгкий кивок при торможении: пружина получает импульс от потери скорости.
    const decel = Math.max(0, this.prevSpeed - speed) / Math.max(dt, 1e-3);
    this.prevSpeed = speed;
    this.settleV += (-this.settle * 70 - this.settleV * 11 + clamp(decel, 0, 6) * 0.055) * dt;
    this.settle += this.settleV * dt;
    this.breath += dt;

    const k = this.intensity;
    const step = this.phase * Math.PI * 2;
    // Нижняя точка совпадает с касанием стопы; вторая гармоника убирает «синусоидальность».
    this.offsetY = k * (this.weight * (-0.0068 * Math.cos(step) - 0.0014 * Math.cos(step * 2 + 0.6)) - this.settle * 0.35
      + 0.0010 * Math.sin(this.breath * 1.55));
    this.offsetX = k * this.weight * 0.0070 * Math.sin(this.phase * Math.PI);
    this.roll = k * this.weight * 0.0021 * Math.sin(this.phase * Math.PI);
    this.pitch = k * (this.weight * 0.0012 * Math.sin(step + 0.5) - this.settle * 0.12);
  }
}
