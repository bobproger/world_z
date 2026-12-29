import { PerspectiveCamera, Vector3 } from 'three';
import { AudioEngine } from '../audio/AudioEngine';
import { Footsteps } from '../audio/Footsteps';
import { HeadMotion } from '../camera/HeadMotion';
import { Input } from '../input/Input';
import { Benchmark } from '../perf/Benchmark';
import { Diagnostics } from '../perf/Diagnostics';
import { Governor } from '../perf/Governor';
import { GpuTimer, gpuInfo } from '../perf/GpuTimer';
import { AutoProfiler, PROFILES, initialProfile, launchSettled, launchStarted, type QualityProfile } from '../perf/Quality';
import { Physics } from '../physics/Physics';
import { PlayerController } from '../physics/PlayerController';
import { arraysWork } from '../render/ArrayTexture';
import { ExposureMap } from '../render/Exposure';
import { PlanarReflection } from '../render/Reflections';
import { RenderHost, UnsupportedError } from '../render/Renderer';
import { Assets } from '../resources/Assets';
import { LoadingScreen, Menu, showFailure } from '../ui/Ui';
import { Life } from '../world/Life';
import { World } from '../world/World';
import type { WorldDef } from '../world/types';
import { Settings, type ProfileName } from './Settings';

const BASE = './assets/';

export class App {
  readonly settings = new Settings();
  readonly camera = new PerspectiveCamera(62, 1, 0.08, 420);
  readonly head = new HeadMotion();
  quality!: QualityProfile;
  host!: RenderHost;
  input!: Input;
  player!: PlayerController;
  physics!: Physics;
  world!: World;
  audio!: AudioEngine;
  steps!: Footsteps;
  diag!: Diagnostics;
  governor!: Governor;
  timer!: GpuTimer;
  gpu = { name: '', software: false };
  ready = false;
  errors: string[] = [];
  frames = 0;
  /** Внешнее управление камерой для съёмки ракурсов в тестах и для замера. */
  freeView: { p: Vector3; yaw: number; pitch: number } | null = null;
  /** Свой множитель экспозиции вместо карты: им пользуется измеритель экспозиции. */
  exposure = 0;

  private def!: WorldDef;
  private assets!: Assets;
  private life!: Life;
  private reflection!: PlanarReflection;
  private auto!: AutoProfiler;
  private menu!: Menu;
  private bench: Benchmark | null = null;
  private exposureMap: ExposureMap | null = null;
  private last = 0;
  private time = 0;
  private paused = false;
  private fwd = new Vector3();
  private off = new Vector3();
  private passes = '';

  constructor(private view: HTMLElement, private touch: HTMLElement, private ui: HTMLElement) {}

  async start(): Promise<void> {
    const loading = new LoadingScreen(this.ui);
    this.host = new RenderHost(this.view);
    const gl = this.host.gl.getContext() as WebGL2RenderingContext;
    this.enable(gl);
    this.gpu = gpuInfo(gl); this.timer = new GpuTimer(gl);
    const forced = new URLSearchParams(location.search).get('profile') as ProfileName | null;
    const back = this.resumePoint(), chosen = this.settings.values.profile;
    const want = forced ?? (chosen === 'auto' && back ? back.profile : chosen);
    this.quality = PROFILES[want === 'auto' ? initialProfile(gl) : want] ?? PROFILES.low;
    launchStarted(this.quality.name);
    this.host.setQuality(this.quality);
    this.assets = new Assets(BASE);
    this.assets.onProgress = (f, u) => loading.set(f, label(u));
    this.assets.stage(0, 0.04);

    const [def, physics] = await Promise.all([this.assets.json<WorldDef>('world.json'), Physics.create()]);
    this.def = def; this.physics = physics;
    this.input = new Input(this.touch, this.settings);
    this.diag = new Diagnostics(this.ui);
    this.audio = new AudioEngine(def.sounds, BASE);
    this.steps = new Footsteps(this.audio);
    const audioReady = this.audio.load((ok, u) => { if (!ok) this.errors.push(`звук ${u}`); });

    this.assets.stage(0.04, 0.14);
    await this.loadColliders();
    this.assets.stage(0.14, 0.9);
    await this.loadScene();
    await audioReady;
    def.beds.forEach((b) => this.audio.addBed(b));
    def.emitters.forEach((e) => this.audio.addEmitter(e));
    this.audio.maxVoices = this.quality.maxVoices;
    this.audio.occluded = (from, x, y, z) => this.physics.blocked(from, { x, y, z }, this.player.collider);

    const s = back ?? def.spawn;
    this.player = new PlayerController(this.physics, new Vector3(...s.p));
    this.input.setView(s.yaw, s.pitch);
    this.head.onStep = (foot, speed) => this.steps.step(foot, speed, this.player.surface, this.world.waterAt(this.player.eye.x, this.player.eye.z));
    this.bindUi();

    loading.set(0.93, 'Земля и стены рядом с вами');
    this.player.update(0.016, s.yaw, this.input.move);
    await this.settle(6000);
    loading.set(1, 'Готово');
    this.ready = true;
    this.input.enabled = true;
    this.last = performance.now();
    this.host.gl.setAnimationLoop(this.tick);
    loading.done();
    setTimeout(launchSettled, 5000);
  }

  /** Сборка ассетов снимает деревья и отражения прямо из игры (tools/bake/capture.mjs). */
  async capture(): Promise<import('../world/Capture').Capture> { const { Capture } = await import('../world/Capture'); return new Capture(this.host.gl, this.world); }

  /** Расширения нужно включить до первого шейдера и первой текстуры, и заново — после потери контекста. */
  private enable(gl: WebGL2RenderingContext): void {
    gl.getExtension('WEBGL_multi_draw');
    if (!gl.getExtension('WEBGL_compressed_texture_astc')) throw new UnsupportedError('Видеокарта не поддерживает сжатие ASTC');
    if (!arraysWork(gl)) throw new UnsupportedError('Драйвер не принимает массивы текстур ASTC');
  }

  /** Кнопка «Назад» на Android: сначала закрывает меню. Возвращает false, если закрывать нечего и приложение можно свернуть. */
  back(): boolean { if (!this.menu?.open) return false; this.menu.toggle(false); return true; }

  /** Рисует, пока вокруг не загрузятся полные страницы: первый увиденный кадр сразу резкий. */
  async settle(limit = 4000): Promise<void> {
    const t = performance.now();
    this.renderFrame(0.016);
    while (performance.now() - t < limit) {
      await new Promise((r) => setTimeout(r, 0));
      this.world.update(this.camera, null); this.world.pages.pump(true);
      if (this.world.pages.idle) break;
    }
    this.reflection.snap = true;
    this.renderFrame(0.016);
  }

  private async loadColliders(): Promise<void> {
    const c = this.def.colliders;
    const meshes = await Promise.all(c.meshes.map(async (m) => {
      const b = await this.assets.binary(m.file);
      return { v: new Float32Array(b, 0, m.vertices * 3), i: new Uint32Array(b, m.vertices * 12, m.indices), s: m.s };
    }));
    this.physics.add({ boxes: c.boxes, cylinders: c.cylinders, meshes });
  }

  private async loadScene(): Promise<void> {
    const b = this.def.bounds;
    if (this.def.exposureMap) this.exposureMap = new ExposureMap(new Int8Array(await this.assets.binary(this.def.exposureMap.file)), this.def.exposureMap.cell, [b.min[0], b.min[2], b.max[0] - b.min[0], b.max[2] - b.min[2]]);
    this.world = new World(this.def, this.host.gl, this.assets, this.quality);
    this.reflection = new PlanarReflection(this.quality.reflectionScale, this.world.uniforms);
    await this.world.load();
    this.life = new Life(this.world.scene, this.def.life?.crowns ?? [], this.def.life?.drips ?? [], this.world.fans, this.world.uniforms);
    this.host.onResize = (w, h) => {
      this.camera.aspect = w / h;
      this.camera.updateProjectionMatrix();
      const c = this.host.gl.domElement;
      this.reflection.resize(c.width, c.height);
    };
    this.host.apply();
  }

  private bindUi(): void {
    this.menu = new Menu(this.ui, this.settings);
    this.menu.onOpen = (o) => { this.input.enabled = !o; this.input.release(); };
    this.menu.onRespawn = () => { this.player.teleport(new Vector3(...this.def.spawn.p)); this.input.setView(this.def.spawn.yaw, this.def.spawn.pitch); };
    this.menu.onBenchmark = () => { this.bench = new Benchmark(this, this.def.views, this.ui); };
    this.input.onToggleMenu = () => this.menu.toggle();
    this.input.onFirstGesture = () => void this.audio.resume(this.settings.values.volume);
    this.governor = new Governor(this.quality, (s) => this.host.setScale(s));
    this.governor.enabled = !new URLSearchParams(location.search).has('fixed');
    this.auto = new AutoProfiler((p) => this.switchProfile(p));
    this.diag.show(this.settings.values.diagnostics);
    this.settings.onChange((s, k) => {
      if (k === 'volume') this.audio.setVolume(s.volume);
      if (k === 'headMotion') this.head.intensity = s.headMotion;
      if (k === 'diagnostics') this.diag.show(s.diagnostics);
      if (k === 'profile' && s.profile !== 'auto') this.switchProfile(s.profile);
    });
    this.head.intensity = this.settings.values.headMotion;
    document.addEventListener('visibilitychange', () => {
      this.paused = document.hidden;
      if (document.hidden) void this.audio.suspend();
      else { this.last = performance.now(); void this.audio.resume(this.settings.values.volume); }
    });
    this.host.onLost = () => { this.paused = true; };
    // Буферы и шейдеры three.js восстановит сам; массивы текстур заливали мы — нам их и повторять.
    this.host.onRestored = () => { this.enable(this.host.gl.getContext() as WebGL2RenderingContext); void this.world.restore().then(() => { this.reflection.snap = true; this.paused = false; this.last = performance.now(); }); this.timer.reset(); };
  }

  /** Размер массивов страниц зависит от профиля, поэтому сохраняем место и перезагружаем сцену целиком. */
  switchProfile(p: ProfileName): void {
    if (p === this.quality.name || this.bench) return;
    try { sessionStorage.setItem('reality.resume', JSON.stringify({ p: [this.player.eye.x, this.player.feetY, this.player.eye.z], yaw: this.input.yaw, pitch: this.input.pitch, profile: p })); } catch { /* без сохранения места */ }
    location.reload();
  }

  /** После смены профиля страница перезагружается; возвращаем игрока на то же место. */
  private resumePoint(): { p: [number, number, number]; yaw: number; pitch: number; profile: ProfileName } | null {
    try {
      const raw = sessionStorage.getItem('reality.resume');
      sessionStorage.removeItem('reality.resume');
      const r = raw ? (JSON.parse(raw) as { p: [number, number, number]; yaw: number; pitch: number; profile: ProfileName }) : null;
      return r && r.p.every(Number.isFinite) ? { ...r, p: [r.p[0], r.p[1] + 0.05, r.p[2]] } : null;
    } catch { return null; }
  }

  /**
   * Промежуток между кадрами, мс. Экран телефона обновляется 90–120 раз в секунду: если рисовать «как успеем», кадры выходят
   * через 25, 33 и 41 мс вперемешку, и это видно как рывки. Ровные 33 мс плавнее и меньше греют. Пока профиль подбирается, не ограничиваем.
   */
  private get pace(): number {
    if (this.bench || !this.governor.enabled) return 0;
    const f = this.settings.values.fps, auto = this.settings.values.profile === 'auto';
    if (f !== 'auto') return f ? 1000 / f : 0;
    return (this.quality.name === 'low' || this.quality.name === 'medium') && (!auto || this.governor.settled) && !this.gpu.software ? 1000 / 30 : 0;
  }

  private tick = (now: number): void => {
    const ms = now - this.last;
    if (ms < this.pace - 4) return; // этот кадр экрана пропускаем
    this.last = now;
    if (this.paused || ms <= 0) return;
    const dt = Math.min(ms / 1000, 0.1), t0 = performance.now(), G = this.governor;
    this.simulate(dt);
    this.timer.begin();
    this.renderFrame(dt);
    const cpu = performance.now() - t0;
    this.timer.end();
    const work = this.timer.ms ? Math.max(this.timer.ms, cpu) : 0;
    G.update(ms, work);
    this.bench?.frame(ms, cpu, this.timer.ms);
    if (this.bench?.done) this.bench = null;
    if (this.diag.frame(ms, cpu, this.timer.ms, this.host.gl, () => ({
      profile: this.quality.name, auto: this.settings.values.profile === 'auto', scale: this.host.scale, level: G.level, detail: G.detail, objects: this.world.visibleObjects,
      pages: `${this.world.pages.resident}${this.world.pages.loading ? ` (+${this.world.pages.loading})` : ''}`, voices: this.audio.active, memoryMB: this.world.memory / 1048576, passes: this.passes,
      gpu: this.gpu.name, software: this.gpu.software, triangles: this.world.triangles,
      extra: `${this.player.surface}  вода ${this.world.waterAt(this.player.eye.x, this.player.eye.z).toFixed(2)}  x ${this.player.eye.x.toFixed(1)} z ${this.player.eye.z.toFixed(1)}`,
    })) && !this.bench && G.enabled) {
      const auto = this.settings.values.profile === 'auto', load = (work || this.diag.frameMs) / this.quality.targetMs;
      if (auto) this.auto.sample(this.quality.name, Math.max(load, this.diag.frameMs > this.quality.targetMs * 1.18 ? this.diag.frameMs / this.quality.targetMs : 0), G.level);
      G.settled = !auto || this.auto.settled(this.quality.name);
    }
  };

  simulate(dt: number): void {
    this.input.update(dt);
    this.player.update(dt, this.input.yaw, this.input.move);
    this.head.update(this.player.distance, this.player.speed, this.player.grounded, dt);
    this.camera.getWorldDirection(this.fwd);
    this.audio.update(this.camera.position, this.fwd, dt);
  }

  renderFrame(dt: number): void {
    this.time += dt;
    const c = this.camera, h = this.head, v = this.freeView, W = this.world, u = W.uniforms, q = this.quality, gl = this.host.gl, G = this.governor as Governor | undefined;
    const yaw = v ? v.yaw : this.input.yaw, pitch = v ? v.pitch : this.input.pitch + h.pitch;
    c.rotation.set(pitch, yaw, v ? 0 : h.roll, 'YXZ');
    if (v) c.position.copy(v.p);
    else c.position.copy(this.player.eye).add(this.off.set(Math.cos(yaw) * h.offsetX, h.offsetY, -Math.sin(yaw) * h.offsetX));
    c.updateMatrixWorld();
    c.getWorldDirection(this.fwd);
    (u['uCam']!.value as Vector3).copy(c.position); u['uTime']!.value = this.time;
    u['uExposure']!.value = this.exposure || this.def.exposure * (this.exposureMap?.update(c.position.x, c.position.z, yaw, pitch, v || this.frames === 0 ? 1e3 : dt) ?? 1);
    W.detail = G?.detail ?? 1;
    this.life.update(dt, c.position);
    gl.info.reset();
    this.reflection.axes(c, gl.domElement.width, gl.domElement.height);
    const every = q.reflectionEveryN * (G?.mirrorSkip ?? 1), mirror = (v !== null && !this.bench) || this.frames % every === 0;
    if (mirror) {
      W.update(c, this.reflection.level(W.waterLevel(c.position.x, c.position.z, this.fwd)));
      this.reflection.render(gl, W.mirror, c);
    }
    W.update(c, null);
    gl.render(W.scene, c);
    this.passes = `1 + лужи раз в ${every}`;
    this.frames++;
  }

  /** Для замера: текущая доля времени отражения и разрешение не должны плыть. */
  get benchmarking(): boolean { return this.bench !== null; }
}

function label(url: string): string {
  if (/far|prop_tex|fine|rooms/.test(url)) return 'Земля, стены и материалы';
  if (/trees|props|cars|glass|wires/.test(url)) return 'Деревья, машины и предметы';
  if (/sky|env|exposure/.test(url)) return 'Свет и небо';
  return 'Данные квартала';
}

export function fatal(ui: HTMLElement, e: unknown): void {
  const msg = e instanceof Error ? `${e.message}` : String(e);
  if (e instanceof Error && e.name === 'UnsupportedError' || /WebGL/.test(msg)) {
    showFailure(ui, 'Устройство не поддерживает нужную графику', 'Для прогулки нужны WebGL 2 и сжатие текстур ASTC. Обновите Android System WebView или браузер и включите аппаратное ускорение.', msg);
  } else showFailure(ui, 'Не удалось загрузить квартал', 'Проверьте, что файлы приложения установлены полностью, и запустите его заново.', msg);
}
