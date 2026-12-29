import type { ProfileName } from '../core/Settings';

export interface QualityProfile {
  name: ProfileName;
  maxPixelRatio: number;
  minScale: number;          // нижняя граница динамического разрешения
  maxScale: number;          // верхняя: на экране телефона три точки на пиксель CSS, запас скорости тратим на чёткость
  targetMs: number;
  shadowMapSize: number;     // 0 — только запечённая тень
  shadowRadius: number;      // радиус зоны динамических теней, м
  shadowEveryN: number;      // обновлять карту теней раз в N кадров
  reflection: 'probe' | 'planar';
  reflectionScale: number;
  reflectionEveryN: number;
  reflectionReach: number;   // дальше этого расстояния до воды зеркальный проход не нужен, м
  parallax: boolean;
  detailMaps: boolean;
  grassRadius: number;
  grassDensity: number;
  turfRadius: number;        // густая короткая трава и подробная земля у ног, м; 0 — нет
  debrisRadius: number;
  lodBias: number;           // >1 — детальные LOD держатся дальше
  anisotropy: number;
  textureTier: 0 | 1;        // 0 — половинное разрешение, 1 — полное
  post: boolean;
  activeRadius: number;      // радиус загрузки детальных ячеек
  maxVoices: number;
}

export const PROFILES: Record<ProfileName, QualityProfile> = {
  low: {
    name: 'low', maxPixelRatio: 1.0, minScale: 0.55, maxScale: 2, targetMs: 33.3, shadowMapSize: 0, shadowRadius: 0, shadowEveryN: 0,
    reflection: 'planar', reflectionScale: 0.3, reflectionEveryN: 3, reflectionReach: 13, parallax: false, detailMaps: true, grassRadius: 11, grassDensity: 0.45, turfRadius: 0,
    debrisRadius: 8, lodBias: 0.6, anisotropy: 4, textureTier: 0, post: false, activeRadius: 38, maxVoices: 10,
  },
  medium: {
    name: 'medium', maxPixelRatio: 1.25, minScale: 0.6, maxScale: 1.7, targetMs: 33.3, shadowMapSize: 1024, shadowRadius: 14, shadowEveryN: 2,
    reflection: 'planar', reflectionScale: 0.25, reflectionEveryN: 2, reflectionReach: 17, parallax: false, detailMaps: true, grassRadius: 17, grassDensity: 0.7, turfRadius: 1.6,
    debrisRadius: 13, lodBias: 1.0, anisotropy: 4, textureTier: 1, post: false, activeRadius: 50, maxVoices: 16,
  },
  high: {
    name: 'high', maxPixelRatio: 1.5, minScale: 0.65, maxScale: 1.35, targetMs: 25, shadowMapSize: 2048, shadowRadius: 20, shadowEveryN: 1,
    reflection: 'planar', reflectionScale: 0.4, reflectionEveryN: 1, reflectionReach: 17, parallax: true, detailMaps: true, grassRadius: 26, grassDensity: 1.0, turfRadius: 2.2,
    debrisRadius: 20, lodBias: 1.45, anisotropy: 8, textureTier: 1, post: false, activeRadius: 70, maxVoices: 20,
  },
  ultra: {
    name: 'ultra', maxPixelRatio: 2, minScale: 0.75, maxScale: 1, targetMs: 16.7, shadowMapSize: 4096, shadowRadius: 26, shadowEveryN: 1,
    reflection: 'planar', reflectionScale: 0.6, reflectionEveryN: 1, reflectionReach: 17, parallax: true, detailMaps: true, grassRadius: 38, grassDensity: 1.35, turfRadius: 2.3,
    debrisRadius: 30, lodBias: 2.2, anisotropy: 16, textureTier: 1, post: true, activeRadius: 120, maxVoices: 28,
  },
};
export const ORDER: ProfileName[] = ['low', 'medium', 'high', 'ultra'];

/** Что показали прошлые запуски на этом устройстве: рабочий профиль и потолок, который оно уже не вытянуло. */
interface Memory { profile: ProfileName; ceiling: number; crash?: number }
const KEY = 'reality.auto';
function recall(): Memory | null {
  try {
    const m = JSON.parse(localStorage.getItem(KEY) ?? 'null') as Memory | null;
    return m && ORDER.includes(m.profile) && Number.isInteger(m.ceiling) ? m : null;
  } catch { return null; }
}
function remember(m: Memory): void { try { localStorage.setItem(KEY, JSON.stringify({ crash: recall()?.crash, ...m })); } catch { /* без памяти каждый запуск подбирает заново */ } }

const LAUNCH = 'reality.launch';
/**
 * Отметка «запуск начат» снимается, когда игра проработала несколько секунд. Если при следующем старте она на месте,
 * прошлый запуск оборвался — скорее всего, не хватило памяти, и такой профиль автоматически больше не берём.
 */
export function launchStarted(p: ProfileName): void { try { localStorage.setItem(LAUNCH, p); } catch { /* не критично */ } }
export function launchSettled(): void { try { localStorage.removeItem(LAUNCH); } catch { /* не критично */ } }
function brokenLaunch(): number { try { return ORDER.indexOf(localStorage.getItem(LAUNCH) as ProfileName); } catch { return -1; } }

/**
 * Стартовая оценка по возможностям рендерера. Это только отправная точка:
 * окончательный профиль выбирает AutoProfiler по измеренному времени кадра.
 */
export function initialProfile(gl: WebGL2RenderingContext): ProfileName {
  const broken = brokenLaunch();
  if (broken > 0) { const p = ORDER[broken - 1]!; remember({ profile: p, ceiling: broken - 1, crash: broken - 1 }); return p; }
  const known = recall();
  if (known) return known.profile;
  // Android WebView не всегда сообщает о грубом указателе, поэтому смотрим и на строку браузера.
  const mobile = matchMedia('(pointer: coarse)').matches || /Android|iPhone|iPad|Mobile/i.test(navigator.userAgent);
  const maxTex = gl.getParameter(gl.MAX_TEXTURE_SIZE) as number;
  const cores = navigator.hardwareConcurrency || 4;
  if (!mobile) return maxTex >= 16384 && cores >= 8 ? 'high' : 'medium';
  return 'low'; // телефон начинает с лёгкого профиля: повысить по замеру безопаснее, чем начать с рывков
}

/**
 * Игрок сам ограничил число треугольников: нагрузку держит круг вокруг него, поэтому качество берём высокое, а не лёгкое.
 * Ниже опускаемся, только если на этом устройстве высокое качество уже обрывало запуск.
 */
export function limitedProfile(): ProfileName { return ORDER[Math.min(ORDER.indexOf('high'), recall()?.crash ?? ORDER.length)]!; }

/** Повышает или понижает профиль по устойчивому времени кадра, с длинным гистерезисом. */
export class AutoProfiler {
  private seconds = 0;
  private good = 0;
  private bad = 0;
  private cooldown = 6;
  private ceiling: number = recall()?.ceiling ?? ORDER.length - 1;

  constructor(private apply: (p: ProfileName) => void) {}

  /** Дальше повышать нечего или незачем: потолок известен либо за полминуты запаса не нашлось. */
  settled(current: ProfileName): boolean { return ORDER.indexOf(current) >= this.ceiling || this.seconds > 30; }

  /** Вызывается раз в секунду со средним временем кадра и текущей долей разрешения. */
  sample(current: ProfileName, avgMs: number, scale: number): void {
    this.seconds++;
    if (this.cooldown > 0) { this.cooldown--; return; }
    const p = PROFILES[current];
    const i = ORDER.indexOf(current);
    if (avgMs > p.targetMs * 1.18 && scale <= p.minScale + 0.03) { this.bad++; this.good = 0; }
    else if (avgMs < p.targetMs * 0.62 && scale >= 0.99) { this.good++; this.bad = 0; }
    else { this.good = Math.max(0, this.good - 1); this.bad = Math.max(0, this.bad - 1); }
    if (this.bad >= 4 && i > 0) {
      this.ceiling = i - 1; // не возвращаемся на профиль, который устройство уже не вытянуло
      this.change(ORDER[i - 1]!);
    } else if (this.good >= 12 && i < this.ceiling) this.change(ORDER[i + 1]!);
  }

  private change(p: ProfileName): void { this.good = this.bad = this.seconds = 0; this.cooldown = 8; remember({ profile: p, ceiling: this.ceiling }); this.apply(p); }
}
