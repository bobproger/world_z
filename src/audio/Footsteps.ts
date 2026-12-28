import { clamp } from '../core/math';
import type { Surface } from '../physics/Physics';
import type { AudioEngine } from './AudioEngine';

/** Подбирает запись шага по поверхности и глубине воды под стопой. */
export class Footsteps {
  last = '';
  count = 0;
  constructor(private audio: AudioEngine) {}

  step(foot: 0 | 1, speed: number, surface: Surface, water: number): void {
    const loud = clamp(0.35 + speed * 0.38, 0.35, 1.25);
    const pan = foot ? 0.13 : -0.13;
    const id = water > 0.55 ? 'step_puddle' : `step_${surface}`;
    this.last = id; this.count++;
    this.audio.oneShot(id, loud, pan);
    if (water > 0.15 && water <= 0.55) this.audio.oneShot('step_wet', loud * water * 1.4, pan);
  }
}
