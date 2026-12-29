import type { ProfileName } from '../core/Settings';

/**
 * Профили отличаются дальностью подробностей, отражением и чёткостью. Картинка ближе десяти метров у всех одна и та же:
 * те же страницы земли и стен, те же модели, те же листья.
 */
export interface QualityProfile {
  name: ProfileName;
  maxPixelRatio: number;
  minScale: number;          // нижняя граница динамического разрешения
  maxScale: number;
  targetMs: number;
  minDetail: number;         // до какой доли регулятор может проредить даль
  detail: number;            // густота дальних крон и травы
  lod: number;               // >1 — подробные модели держатся дальше
  pageReach: number;         // >1 — полные страницы держатся дальше
  groundLayers: number;      // сколько полных страниц земли помещается в видеопамять
  wallLayers: number;
  anisotropy: number;
  grassRadius: number;
  grassDensity: number;      // доля от полной густоты (около 2400 травинок на квадратный метр)
  reflectionScale: number;
  reflectionEveryN: number;
  maxVoices: number;
}

export const PROFILES: Record<ProfileName, QualityProfile> = {
  low: {
    name: 'low', maxPixelRatio: 1.0, minScale: 0.7, maxScale: 2, targetMs: 33.3, minDetail: 0.35, detail: 0.7, lod: 0.8, pageReach: 1, groundLayers: 36, wallLayers: 18, anisotropy: 4,
    grassRadius: 16, grassDensity: 0.6, reflectionScale: 0.3, reflectionEveryN: 3, maxVoices: 10,
  },
  medium: {
    name: 'medium', maxPixelRatio: 1.25, minScale: 0.7, maxScale: 1.7, targetMs: 33.3, minDetail: 0.4, detail: 1, lod: 1, pageReach: 1.1, groundLayers: 40, wallLayers: 20, anisotropy: 4,
    grassRadius: 22, grassDensity: 0.8, reflectionScale: 0.33, reflectionEveryN: 2, maxVoices: 16,
  },
  high: {
    name: 'high', maxPixelRatio: 1.75, minScale: 0.7, maxScale: 1.3, targetMs: 25, minDetail: 0.5, detail: 2, lod: 1.6, pageReach: 1.5, groundLayers: 72, wallLayers: 32, anisotropy: 8,
    grassRadius: 34, grassDensity: 1, reflectionScale: 0.45, reflectionEveryN: 1, maxVoices: 20,
  },
  ultra: {
    name: 'ultra', maxPixelRatio: 2, minScale: 0.75, maxScale: 1, targetMs: 16.7, minDetail: 0.6, detail: 3.5, lod: 2.4, pageReach: 2, groundLayers: 110, wallLayers: 48, anisotropy: 16,
    grassRadius: 48, grassDensity: 1, reflectionScale: 0.6, reflectionEveryN: 1, maxVoices: 28,
  },
};
export const ORDER: ProfileName[] = ['low', 'medium', 'high', 'ultra'];

/** Что показали прошлые запуски на этом устройстве: рабочий профиль и потолок, который оно уже не вытянуло. */
interface Memory { profile: ProfileName; ceiling: number }
const KEY = 'reality.auto.v3';                       // замеры прошлых версий к новому движку не относятся
function recall(): Memory | null {
  try {
    const m = JSON.parse(localStorage.getItem(KEY) ?? 'null') as Memory | null;
    return m && ORDER.includes(m.profile) && Number.isInteger(m.ceiling) ? m : null;
  } catch { return null; }
}
function remember(m: Memory): void { try { localStorage.setItem(KEY, JSON.stringify(m)); } catch { /* без памяти каждый запуск подбирает заново */ } }

const LAUNCH = 'reality.launch';
/**
 * Отметка «запуск начат» снимается, когда игра проработала несколько секунд. Если при следующем старте она на месте,
 * прошлый запуск оборвался — скорее всего, не хватило памяти, и такой профиль автоматически больше не берём.
 */
export function launchStarted(p: ProfileName): void { try { localStorage.setItem(LAUNCH, p); } catch { /* не критично */ } }
export function launchSettled(): void { try { localStorage.removeItem(LAUNCH); } catch { /* не критично */ } }
function brokenLaunch(): number { try { return ORDER.indexOf(localStorage.getItem(LAUNCH) as ProfileName); } catch { return -1; } }

/** Стартовая оценка. Окончательный профиль выбирает AutoProfiler по измеренному времени кадра. */
export function initialProfile(gl: WebGL2RenderingContext): ProfileName {
  const broken = brokenLaunch();
  if (broken > 0) { const p = ORDER[broken - 1]!; remember({ profile: p, ceiling: broken - 1 }); return p; }
  const known = recall();
  if (known) return known.profile;
  // Android WebView не всегда сообщает о грубом указателе, поэтому смотрим и на строку браузера.
  const mobile = matchMedia('(pointer: coarse)').matches || /Android|iPhone|iPad|Mobile/i.test(navigator.userAgent);
  const maxTex = gl.getParameter(gl.MAX_TEXTURE_SIZE) as number;
  const cores = navigator.hardwareConcurrency || 4;
  if (!mobile) return maxTex >= 16384 && cores >= 8 ? 'high' : 'medium';
  return 'low'; // телефон начинает с лёгкого профиля: повысить по замеру безопаснее, чем начать с рывков
}

/** Повышает или понижает профиль по устойчивому времени кадра, с длинным гистерезисом. */
export class AutoProfiler {
  private seconds = 0;
  private good = 0;
  private bad = 0;
  private cooldown = 8;
  private ceiling: number = recall()?.ceiling ?? ORDER.length - 1;

  constructor(private apply: (p: ProfileName) => void) {}

  /** Дальше повышать нечего или незачем: потолок известен либо за полминуты запаса не нашлось. */
  settled(current: ProfileName): boolean { return ORDER.indexOf(current) >= this.ceiling || this.seconds > 30; }

  /** Вызывается раз в секунду. load — доля времени кадра, занятая работой; at — насколько регулятор уже урезал кадр (1 — ничего). */
  sample(current: ProfileName, load: number, at: number): void {
    this.seconds++;
    if (this.cooldown > 0) { this.cooldown--; return; }
    const i = ORDER.indexOf(current);
    if (load > 1.18 && at <= 0.05) { this.bad++; this.good = 0; }
    else if (load < 0.62 && at >= 0.99) { this.good++; this.bad = 0; }
    else { this.good = Math.max(0, this.good - 1); this.bad = Math.max(0, this.bad - 1); }
    if (this.bad >= 4 && i > 0) {
      this.ceiling = i - 1; // не возвращаемся на профиль, который устройство уже не вытянуло
      this.change(ORDER[i - 1]!);
    } else if (this.good >= 12 && i < this.ceiling) this.change(ORDER[i + 1]!);
  }

  private change(p: ProfileName): void { this.good = this.bad = this.seconds = 0; this.cooldown = 8; remember({ profile: p, ceiling: this.ceiling }); this.apply(p); }
}
