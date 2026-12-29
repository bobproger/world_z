export type ProfileName = 'low' | 'medium' | 'high' | 'ultra';

export interface UserSettings {
  profile: ProfileName | 'auto';
  /** Частота кадров: 0 — сколько успеет, auto — 30 на телефоне и без ограничения на компьютере. */
  fps: 'auto' | 30 | 60 | 0;
  lookSensitivity: number;
  headMotion: number; // 0..1.5, 0 отключает покачивание полностью
  volume: number;
  hideControls: boolean;
  invertY: boolean;
  diagnostics: boolean;
}

const KEY = 'reality.settings.v1';
const DEFAULTS: UserSettings = {
  profile: 'auto', fps: 'auto', lookSensitivity: 1, headMotion: 1, volume: 0.85,
  hideControls: false, invertY: false, diagnostics: false,
};

type Listener = (s: Readonly<UserSettings>, changed: keyof UserSettings) => void;

export class Settings {
  private data: UserSettings;
  private listeners = new Set<Listener>();

  constructor() {
    this.data = { ...DEFAULTS };
    try {
      const raw = localStorage.getItem(KEY);
      if (raw) this.data = { ...DEFAULTS, ...(JSON.parse(raw) as Partial<UserSettings>) };
    } catch { /* приватный режим: остаёмся на значениях по умолчанию */ }
  }

  get values(): Readonly<UserSettings> { return this.data; }

  set<K extends keyof UserSettings>(key: K, value: UserSettings[K]): void {
    if (this.data[key] === value) return;
    this.data[key] = value;
    try { localStorage.setItem(KEY, JSON.stringify(this.data)); } catch { /* не критично */ }
    for (const l of this.listeners) l(this.data, key);
  }

  onChange(l: Listener): () => void { this.listeners.add(l); return () => this.listeners.delete(l); }
}
