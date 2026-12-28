import type { Settings } from '../core/Settings';
import { clamp, damp } from '../core/math';
import type { MoveIntent } from '../physics/PlayerController';

const STICK_RADIUS = 62;
const PITCH_LIMIT = 1.45;

/** Единая точка ввода: сенсор (левая половина — ходьба, правая — взгляд), мышь и клавиатура. */
export class Input {
  yaw = 0;
  pitch = 0;
  readonly move: MoveIntent = { x: 0, y: 0, slow: false, fast: false };
  onFirstGesture: (() => void) | null = null;
  onToggleMenu: (() => void) | null = null;
  enabled = false;

  private targetYaw = 0;
  private targetPitch = 0;
  private keys = new Set<string>();
  private stickId = -1;
  private lookId = -1;
  private stick = { ox: 0, oy: 0, x: 0, y: 0 };
  private look = { x: 0, y: 0 };
  private base: HTMLElement;
  private knob: HTMLElement;

  constructor(private surface: HTMLElement, private settings: Settings) {
    this.base = document.createElement('div');
    this.base.className = 'stick';
    this.knob = document.createElement('div');
    this.knob.className = 'knob';
    this.base.append(this.knob);
    surface.append(this.base);

    surface.addEventListener('pointerdown', this.down);
    surface.addEventListener('pointermove', this.drag);
    surface.addEventListener('pointerup', this.up);
    surface.addEventListener('pointercancel', this.up);
    surface.addEventListener('contextmenu', (e) => e.preventDefault());
    addEventListener('keydown', (e) => {
      if (e.code === 'Escape' && !document.pointerLockElement) this.onToggleMenu?.();
      if (!e.repeat) this.keys.add(e.code);
      this.gesture();
    });
    addEventListener('keyup', (e) => this.keys.delete(e.code));
    // Потеря фокуса не должна оставлять «залипшую» ходьбу.
    addEventListener('blur', () => this.release());
    document.addEventListener('visibilitychange', () => { if (document.hidden) this.release(); });
    document.addEventListener('mousemove', (e) => {
      if (document.pointerLockElement === surface) this.rotate(e.movementX, e.movementY, 0.0021);
    });
  }

  setView(yaw: number, pitch: number): void {
    this.yaw = this.targetYaw = yaw;
    this.pitch = this.targetPitch = pitch;
  }

  release(): void {
    this.keys.clear();
    this.stickId = this.lookId = -1;
    this.stick.x = this.stick.y = 0;
    this.base.classList.remove('on');
  }

  update(dt: number): void {
    const k = this.keys;
    let x = (k.has('KeyD') || k.has('ArrowRight') ? 1 : 0) - (k.has('KeyA') || k.has('ArrowLeft') ? 1 : 0);
    let y = (k.has('KeyW') || k.has('ArrowUp') ? 1 : 0) - (k.has('KeyS') || k.has('ArrowDown') ? 1 : 0);
    let fast = k.has('ShiftLeft') || k.has('ShiftRight');
    if (this.stickId !== -1) {
      const len = Math.hypot(this.stick.x, this.stick.y);
      const dead = 0.12;
      const g = len > dead ? Math.min(1, (len - dead) / (0.92 - dead)) / len : 0;
      x = this.stick.x * g; y = -this.stick.y * g;
      fast = len > 1.32; // палец далеко за кругом — быстрый шаг
    }
    const off = !this.enabled;
    this.move.x = off ? 0 : x;
    this.move.y = off ? 0 : y;
    this.move.fast = fast;
    this.move.slow = k.has('ControlLeft') || k.has('KeyC');
    // Короткое сглаживание убирает дрожь сенсора, не создавая заметной задержки.
    this.yaw = damp(this.yaw, this.targetYaw, 42, dt);
    this.pitch = damp(this.pitch, this.targetPitch, 42, dt);
  }

  private rotate(dx: number, dy: number, gain: number): void {
    if (!this.enabled) return;
    const s = this.settings.values;
    this.targetYaw -= dx * gain * s.lookSensitivity;
    this.targetPitch = clamp(this.targetPitch - dy * gain * s.lookSensitivity * (s.invertY ? -1 : 1), -PITCH_LIMIT, PITCH_LIMIT);
  }

  private gesture(): void { const f = this.onFirstGesture; if (f) { this.onFirstGesture = null; f(); } }

  private down = (e: PointerEvent): void => {
    this.gesture();
    if (!this.enabled) return;
    if (e.pointerType === 'mouse') { void this.surface.requestPointerLock?.(); return; }
    this.surface.setPointerCapture(e.pointerId);
    if (e.clientX < innerWidth * 0.45 && this.stickId === -1) {
      this.stickId = e.pointerId;
      this.stick = { ox: e.clientX, oy: e.clientY, x: 0, y: 0 };
      this.base.style.transform = `translate(${e.clientX}px, ${e.clientY}px)`;
      this.knob.style.transform = '';
      if (!this.settings.values.hideControls) this.base.classList.add('on');
    } else if (this.lookId === -1) {
      this.lookId = e.pointerId;
      this.look.x = e.clientX; this.look.y = e.clientY;
    }
  };

  private drag = (e: PointerEvent): void => {
    if (e.pointerId === this.stickId) {
      this.stick.x = (e.clientX - this.stick.ox) / STICK_RADIUS;
      this.stick.y = (e.clientY - this.stick.oy) / STICK_RADIUS;
      const l = Math.max(1, Math.hypot(this.stick.x, this.stick.y));
      this.knob.style.transform = `translate(${(this.stick.x / l) * STICK_RADIUS}px, ${(this.stick.y / l) * STICK_RADIUS}px)`;
    } else if (e.pointerId === this.lookId) {
      this.rotate(e.clientX - this.look.x, e.clientY - this.look.y, 0.0046);
      this.look.x = e.clientX; this.look.y = e.clientY;
    }
  };

  private up = (e: PointerEvent): void => {
    if (e.pointerId === this.stickId) { this.stickId = -1; this.stick.x = this.stick.y = 0; this.base.classList.remove('on'); }
    if (e.pointerId === this.lookId) this.lookId = -1;
  };
}
