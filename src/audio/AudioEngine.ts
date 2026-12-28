import type { Vector3 } from 'three';
import { clamp, mulberry32 } from '../core/math';

export interface SoundDef { files: string[]; gain: number; ref?: number; max?: number; rolloff?: number }
export interface SoundBank { [id: string]: SoundDef }
export interface EmitterDef {
  sound: string;
  p: [number, number, number];
  mode: 'loop' | 'random';
  every?: [number, number]; // пауза между случайными событиями, с
  spread?: number;          // разброс положения источника, м
}

interface Voice { src: AudioBufferSourceNode; gain: GainNode; filter: BiquadFilterNode; pan: PannerNode }
interface Emitter { def: EmitterDef; next: number; voice: Voice | null; muffled: number }

/** Web Audio: записи, позиционные источники, приглушение за стенами, предел числа голосов. */
export class AudioEngine {
  readonly ctx: AudioContext;
  occluded: ((from: Vector3, x: number, y: number, z: number) => boolean) | null = null;
  maxVoices = 16;
  active = 0;

  private master: GainNode;
  private limiter: DynamicsCompressorNode;
  private buffers = new Map<string, AudioBuffer>();
  private emitters: Emitter[] = [];
  private beds: Array<{ gain: GainNode; base: number }> = [];
  private rnd = mulberry32(9157);
  private scan = 0;
  private lastPick = new Map<string, number>();
  private started = false;

  constructor(private bank: SoundBank, private base: string) {
    this.ctx = new AudioContext({ latencyHint: 'interactive' });
    this.limiter = this.ctx.createDynamicsCompressor();
    this.limiter.threshold.value = -8;
    this.limiter.ratio.value = 8;
    this.master = this.ctx.createGain();
    this.master.gain.value = 0;
    this.master.connect(this.limiter).connect(this.ctx.destination);
  }

  async load(onFile: (ok: boolean, url: string) => void): Promise<void> {
    const urls = new Set(Object.values(this.bank).flatMap((d) => d.files));
    await Promise.all([...urls].map(async (f) => {
      try {
        const r = await fetch(this.base + f);
        if (!r.ok) throw new Error(String(r.status));
        this.buffers.set(f, await this.ctx.decodeAudioData(await r.arrayBuffer()));
        onFile(true, f);
      } catch { onFile(false, f); } // без одного звука прогулка возможна
    }));
  }

  get loaded(): number { return this.buffers.size; }

  async resume(volume: number): Promise<void> {
    if (this.ctx.state !== 'running') await this.ctx.resume().catch(() => undefined);
    this.setVolume(volume);
    this.started = true;
  }

  async suspend(): Promise<void> { if (this.ctx.state === 'running') await this.ctx.suspend().catch(() => undefined); }

  setVolume(v: number): void { this.master.gain.setTargetAtTime(v * v, this.ctx.currentTime, 0.25); }

  /** Непозиционная подложка: городской гул и ветер. */
  addBed(id: string): void {
    const def = this.bank[id];
    const buf = def && this.buffers.get(def.files[0]!);
    if (!def || !buf) return;
    const src = this.ctx.createBufferSource();
    src.buffer = buf; src.loop = true;
    const gain = this.ctx.createGain();
    gain.gain.value = def.gain;
    src.connect(gain).connect(this.master);
    src.start(0, this.rnd() * buf.duration);
    this.beds.push({ gain, base: def.gain });
  }

  addEmitter(def: EmitterDef): void {
    const [a, b] = def.every ?? [8, 30];
    this.emitters.push({ def, next: this.ctx.currentTime + a * this.rnd() + (def.mode === 'random' ? this.rnd() * (b - a) * 0.6 : 0), voice: null, muffled: -1 });
  }

  /** Разовый звук у слушателя (шаг). Подряд одна и та же запись не повторяется. */
  oneShot(id: string, gain = 1, pan = 0, rate = 1): void {
    const def = this.bank[id];
    if (!def || !this.started) return;
    const buf = this.pick(id, def);
    if (!buf) return;
    const src = this.ctx.createBufferSource();
    src.buffer = buf;
    src.playbackRate.value = rate * (0.94 + this.rnd() * 0.12);
    const g = this.ctx.createGain();
    g.gain.value = def.gain * gain * (0.82 + this.rnd() * 0.3);
    const p = this.ctx.createStereoPanner();
    p.pan.value = pan;
    src.connect(g).connect(p).connect(this.master);
    src.start();
  }

  update(pos: Vector3, forward: Vector3, dt: number): void {
    const L = this.ctx.listener, t = this.ctx.currentTime;
    if (L.positionX) {
      L.positionX.setTargetAtTime(pos.x, t, 0.03); L.positionY.setTargetAtTime(pos.y, t, 0.03); L.positionZ.setTargetAtTime(pos.z, t, 0.03);
      L.forwardX.setTargetAtTime(forward.x, t, 0.03); L.forwardY.setTargetAtTime(forward.y, t, 0.03); L.forwardZ.setTargetAtTime(forward.z, t, 0.03);
      L.upY.value = 1;
    } else { L.setPosition(pos.x, pos.y, pos.z); L.setOrientation(forward.x, forward.y, forward.z, 0, 1, 0); }
    if (!this.started || this.ctx.state !== 'running') return;

    this.scan += dt;
    if (this.scan < 0.2) return;
    this.scan = 0;
    const near = this.emitters
      .map((e) => ({ e, d: Math.hypot(e.def.p[0] - pos.x, e.def.p[1] - pos.y, e.def.p[2] - pos.z) }))
      .sort((a, b) => a.d - b.d);
    let used = 0;
    for (const { e, d } of near) {
      const def = this.bank[e.def.sound];
      if (!def) continue;
      const audible = d < (def.max ?? 60) && used < this.maxVoices;
      if (e.def.mode === 'loop') {
        if (audible && !e.voice) e.voice = this.spawn(e, true);
        else if (!audible && e.voice) { this.stop(e.voice); e.voice = null; }
      } else if (audible && !e.voice && t >= e.next) {
        e.voice = this.spawn(e, false);
        const [a, b] = e.def.every ?? [8, 30];
        e.next = t + a + this.rnd() * (b - a);
        const v = e.voice;
        if (v) v.src.onended = () => { v.pan.disconnect(); if (e.voice === v) e.voice = null; };
      }
      if (e.voice) {
        used++;
        // Стена между источником и слушателем срезает верх и ослабляет звук.
        const o = this.occluded?.(pos, ...e.def.p) ? 1 : 0;
        if (o !== e.muffled) {
          e.muffled = o;
          e.voice.filter.frequency.setTargetAtTime(o ? 650 : 18000, t, 0.18);
          e.voice.gain.gain.setTargetAtTime(def.gain * (o ? 0.42 : 1), t, 0.18);
        }
      }
    }
    this.active = used + this.beds.length;
    // Ветер дышит: медленное неравномерное изменение подложки.
    this.beds.forEach((b, i) => b.gain.gain.setTargetAtTime(b.base * (0.8 + 0.25 * Math.sin(t * 0.071 + i * 2.1) + 0.12 * Math.sin(t * 0.19 + i)), t, 1.2));
  }

  private pick(id: string, def: SoundDef): AudioBuffer | undefined {
    let i = Math.floor(this.rnd() * def.files.length);
    if (def.files.length > 1 && i === this.lastPick.get(id)) i = (i + 1) % def.files.length;
    this.lastPick.set(id, i);
    return this.buffers.get(def.files[i]!);
  }

  private spawn(e: Emitter, loop: boolean): Voice | null {
    const def = this.bank[e.def.sound]!;
    const buf = this.pick(e.def.sound, def);
    if (!buf) return null;
    const c = this.ctx, src = c.createBufferSource(), gain = c.createGain(), filter = c.createBiquadFilter(), pan = c.createPanner();
    src.buffer = buf; src.loop = loop;
    src.playbackRate.value = loop ? 0.96 + this.rnd() * 0.08 : 0.93 + this.rnd() * 0.14;
    filter.type = 'lowpass'; filter.frequency.value = 18000;
    pan.panningModel = this.maxVoices > 10 ? 'HRTF' : 'equalpower';
    pan.distanceModel = 'inverse';
    pan.refDistance = def.ref ?? 2; pan.rolloffFactor = def.rolloff ?? 1.2; pan.maxDistance = def.max ?? 60;
    const s = e.def.spread ?? 0;
    pan.positionX.value = e.def.p[0] + (this.rnd() - 0.5) * 2 * s;
    pan.positionY.value = e.def.p[1] + (this.rnd() - 0.5) * s * 0.5;
    pan.positionZ.value = e.def.p[2] + (this.rnd() - 0.5) * 2 * s;
    gain.gain.value = 0;
    gain.gain.setTargetAtTime(def.gain, c.currentTime, loop ? 0.6 : 0.015);
    src.connect(filter).connect(gain).connect(pan).connect(this.master);
    src.start(0, loop ? this.rnd() * buf.duration : 0);
    e.muffled = -1;
    return { src, gain, filter, pan };
  }

  private stop(v: Voice): void {
    const t = this.ctx.currentTime;
    v.gain.gain.setTargetAtTime(0, t, clamp(0.3, 0.05, 1));
    v.src.stop(t + 1.6);
    v.src.onended = () => v.pan.disconnect();
  }
}
