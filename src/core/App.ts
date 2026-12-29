import { PMREMGenerator, PerspectiveCamera, Scene, Vector3, type IUniform, type Texture } from 'three';
import { AudioEngine } from '../audio/AudioEngine';
import { Footsteps } from '../audio/Footsteps';
import { HeadMotion } from '../camera/HeadMotion';
import { Input } from '../input/Input';
import { MaterialLibrary, type MaterialsJson } from '../materials/MaterialLibrary';
import { createLightUniforms } from '../materials/lighting';
import { AdaptiveResolution } from '../perf/AdaptiveResolution';
import { Diagnostics } from '../perf/Diagnostics';
import { AutoProfiler, PROFILES, initialProfile, launchSettled, launchStarted, limitedProfile, type QualityProfile } from '../perf/Quality';
import { Physics } from '../physics/Physics';
import { PlayerController } from '../physics/PlayerController';
import { DrawCircle } from '../render/DrawCircle';
import { LAYER } from '../render/layers';
import { PlanarReflection } from '../render/Reflections';
import { RenderHost } from '../render/Renderer';
import { Sun } from '../render/Sun';
import { Assets } from '../resources/Assets';
import { LoadingScreen, Menu, showFailure } from '../ui/Ui';
import { ExposureMap } from '../render/Exposure';
import { World } from '../world/World';
import type { WorldDef } from '../world/types';
import { Settings, type ProfileName } from './Settings';

const BASE = './assets/';

export class App {
  readonly settings = new Settings();
  readonly scene = new Scene();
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
  ready = false;
  errors: string[] = [];
  frames = 0;
  /** Внешнее управление камерой для съёмки ракурсов в тестах. */
  freeView: { p: Vector3; yaw: number; pitch: number } | null = null;

  private light = createLightUniforms();
  private extra: Record<string, IUniform> = {};
  private def!: WorldDef;
  private assets!: Assets;
  private lib!: MaterialLibrary;
  private sun!: Sun;
  private reflection: PlanarReflection | null = null;
  private circle!: DrawCircle;
  private adaptive!: AdaptiveResolution;
  private auto!: AutoProfiler;
  private menu!: Menu;
  private sky!: Texture;
  private exposureMap: ExposureMap | null = null;
  private strain = 0; // сколько секунд подряд не хватает даже LOW
  private last = 0;
  private time = 0;
  private paused = false;
  private fwd = new Vector3();

  constructor(private view: HTMLElement, private touch: HTMLElement, private ui: HTMLElement) {}

  async start(): Promise<void> {
    const loading = new LoadingScreen(this.ui);
    this.host = new RenderHost(this.view);
    const forced = new URLSearchParams(location.search).get('profile') as ProfileName | null;
    const back = this.resumePoint(), chosen = this.settings.values.profile;
    const want = forced ?? (chosen === 'auto' && back ? back.profile : chosen);
    this.quality = PROFILES[want === 'auto' ? this.autoProfile() : want] ?? PROFILES.low;
    launchStarted(this.quality.name);
    this.host.setQuality(this.quality);
    this.assets = new Assets(BASE, this.host.gl);
    this.assets.onProgress = (f, u) => loading.set(f, label(u));
    this.assets.stage(0, 0.04);

    const [def, mats, physics] = await Promise.all([this.assets.json<WorldDef>('world.json'), this.assets.json<MaterialsJson>('materials.json'), Physics.create()]);
    this.def = def; this.physics = physics;
    this.input = new Input(this.touch, this.settings);
    this.diag = new Diagnostics(this.ui);
    this.audio = new AudioEngine(def.sounds, BASE);
    this.steps = new Footsteps(this.audio);
    const audioReady = this.audio.load((ok, u) => { if (!ok) this.errors.push(`звук ${u}`); });

    this.assets.stage(0.04, 0.14);
    await Promise.all([this.loadLight(), this.loadColliders()]);
    await this.loadScene(mats);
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

    loading.set(0.96, 'Подготовка шейдеров');
    await new Promise((r) => requestAnimationFrame(r));
    this.renderFrame(0.016);
    loading.set(1, 'Готово');
    this.ready = true;
    this.input.enabled = true;
    this.last = performance.now();
    this.host.gl.setAnimationLoop(this.tick);
    loading.done();
    setTimeout(launchSettled, 5000);
  }

  /** Кнопка «Назад» на Android: сначала закрывает меню. Возвращает false, если закрывать нечего и приложение можно свернуть. */
  back(): boolean { if (!this.menu?.open) return false; this.menu.toggle(false); return true; }

  /** «Автоматически»: без ограничения треугольников решает замер скорости, с ограничением — высокое качество в малом круге. */
  private autoProfile(): ProfileName {
    const p = initialProfile(this.host.gl.getContext() as WebGL2RenderingContext); // заодно запоминает оборванный запуск
    return this.settings.values.triangles ? limitedProfile() : p;
  }

  private async loadLight(): Promise<void> {
    const L = this.def.light, u = this.light;
    const [sky, ground, walls, probe] = await Promise.all([
      this.assets.sky('sky.hdr'), this.assets.texture(L.ground.url, { repeat: false }), this.assets.texture(L.walls.url, { repeat: false }), this.assets.volume(L.probe.url, L.probe.dims),
    ]);
    u.uGroundLight.value = ground; u.uWallLight.value = walls; u.uProbe.value = probe;
    u.uGroundRect.value.set(...L.ground.rect);
    u.uProbeMin.value.set(...L.probe.min);
    u.uProbeInv.value.set(1 / L.probe.size[0], 1 / L.probe.size[1], 1 / L.probe.size[2]);
    u.uLightScale.value.set(L.ground.scale, L.walls.scale, L.probe.scale, L.open);
    (this.def.blocks ?? []).slice(0, 6).forEach((b, i) => { u.uBlocks.value[i]!.set(b[0]!, b[1]!, b[2]!, b[3]!); u.uBlockDir.value[i]!.set(b[4]!, b[5]!); });
    this.sky = sky;
    this.applySky();
    this.host.gl.toneMappingExposure = this.def.exposure;
    const b = this.def.bounds;
    if (this.def.exposureMap) this.exposureMap = new ExposureMap(new Int8Array(await this.assets.binary(this.def.exposureMap.file)), this.def.exposureMap.cell, [b.min[0], b.min[2], b.max[0] - b.min[0], b.max[2] - b.min[2]]);
    const S = this.def.sun;
    this.sun = new Sun(this.scene, u, new Vector3(...S.dir), S.color, S.intensity);
  }

  private applySky(): void {
    const S = this.def.sun, pm = new PMREMGenerator(this.host.gl);
    this.scene.environment = pm.fromEquirectangular(this.sky).texture;
    pm.dispose();
    this.scene.background = this.sky;
    this.scene.environmentIntensity = this.scene.backgroundIntensity = S.skyIntensity;
    this.scene.environmentRotation.y = this.scene.backgroundRotation.y = S.skyRotation;
  }

  private async loadColliders(): Promise<void> {
    const c = this.def.colliders;
    const meshes = await Promise.all(c.meshes.map(async (m) => {
      const b = await this.assets.binary(m.file);
      return { v: new Float32Array(b, 0, m.vertices * 3), i: new Uint32Array(b, m.vertices * 12, m.indices), s: m.s };
    }));
    this.physics.add({ boxes: c.boxes, cylinders: c.cylinders, meshes });
  }

  private async loadScene(mats: MaterialsJson): Promise<void> {
    if (this.quality.reflection === 'planar') { this.reflection = new PlanarReflection(this.quality.reflectionScale, this.light.uPeak); Object.assign(this.extra, this.reflection.uniforms); }
    this.assets.stage(0.14, 0.60);
    // Маска земли 2816×4224: при пределе текстуры 4096 (старые телефоны, эмулятор) она не загрузилась бы, и пропали бы лужи и трещины.
    const fit = (url: string): string => (this.host.gl.capabilities.maxTextureSize < 8192 ? url.replace('.ktx2', '.half.ktx2') : url);
    const [gm, dm, wm] = await Promise.all([
      this.assets.texture(fit(this.def.masks.ground), { repeat: false, anisotropy: this.quality.anisotropy }),
      this.assets.texture(fit(this.def.masks.detail), { repeat: false, anisotropy: this.quality.anisotropy }),
      this.assets.texture(fit(this.def.masks.walls), { repeat: false, anisotropy: this.quality.anisotropy }),
    ]);
    this.lib = new MaterialLibrary(this.assets, mats, this.light, this.extra, this.quality);
    await this.lib.prepare(new Set([...Object.keys(mats.surfaces), ...Object.keys(mats.leaves), 'glass_window', 'glass_car', 'lamp_on']), { ground: gm, detail: dm, walls: wm });
    this.assets.stage(0.60, 0.95);
    this.world = new World(this.def, this.scene, this.assets, this.lib, this.quality);
    await this.world.loadBase(new Vector3(...this.def.spawn.p));
    this.circle = new DrawCircle(this.light.uEdge, this.scene, LAYER.MAIN);
    this.circle.setLimit(this.settings.values.triangles * 1000);
    if (this.lib.unknown.size) this.errors.push(`материалы без описания: ${[...this.lib.unknown].join(', ')}`);
    this.bakeSun();
    this.sun.setQuality(this.quality);
    this.host.onResize = (w, h) => {
      this.camera.aspect = w / h;
      this.camera.updateProjectionMatrix();
      const c = this.host.gl.domElement;
      this.light.uRes.value.set(c.width, c.height);
      this.reflection?.resize(c.width, c.height);
    };
    this.host.apply();
  }

  private bakeSun(): void {
    const b = this.def.bounds;
    this.world.showAll();
    this.sun.bakeStatic(this.host.gl, new Vector3(...b.min), new Vector3(...b.max), this.quality.name === 'low' ? 2048 : 4096);
  }

  private bindUi(): void {
    this.menu = new Menu(this.ui, this.settings);
    this.menu.onOpen = (o) => { this.input.enabled = !o; this.input.release();
      // Перезагрузка со сменой качества — только когда игрок закончил двигать ползунок и закрыл меню.
      const s = this.settings.values;
      if (!o && s.profile === 'auto' && s.triangles) this.switchProfile(limitedProfile());
    };
    this.menu.onRespawn = () => { this.player.teleport(new Vector3(...this.def.spawn.p)); this.input.setView(this.def.spawn.yaw, this.def.spawn.pitch); };
    this.input.onToggleMenu = () => this.menu.toggle();
    this.input.onFirstGesture = () => void this.audio.resume(this.settings.values.volume);
    this.adaptive = new AdaptiveResolution((s) => this.host.setScale(s));
    this.adaptive.enabled = !new URLSearchParams(location.search).has('fixed');
    this.auto = new AutoProfiler((p) => this.switchProfile(p));
    this.diag.show(this.settings.values.diagnostics);
    this.settings.onChange((s, k) => {
      if (k === 'volume') this.audio.setVolume(s.volume);
      if (k === 'headMotion') this.head.intensity = s.headMotion;
      if (k === 'triangles') this.circle.setLimit(s.triangles * 1000);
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
    // Текстуры и геометрию three.js загрузит заново сам; карты, нарисованные нами, нужно повторить.
    this.host.onRestored = () => { this.applySky(); this.bakeSun(); this.sun.setQuality(this.quality); this.paused = false; this.last = performance.now(); };
  }

  /** Смена профиля пересобирает материалы, поэтому сохраняем место и перезагружаем сцену целиком. */
  switchProfile(p: ProfileName): void {
    if (p === this.quality.name) return;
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

  private tick = (now: number): void => {
    const ms = now - this.last;
    this.last = now;
    if (this.paused || ms <= 0) return;
    const dt = Math.min(ms / 1000, 0.1);
    this.simulate(dt);
    this.renderFrame(dt);
    this.adaptive.update(ms, this.quality);
    if (this.diag.frame(ms, this.host.gl, () => ({
      profile: this.quality.name, auto: this.settings.values.profile === 'auto', scale: this.adaptive.scale, objects: this.world.visibleObjects,
      cells: this.world.cells, voices: this.audio.active, memoryMB: this.assets.bytes / 1048576,
      extra: `${this.player.surface}  круг ${this.circle.active ? this.circle.radius.toFixed(0) + ' м' : 'весь квартал'}  вода ${this.world.waterAt(this.player.eye.x, this.player.eye.z).toFixed(2)}  x ${this.player.eye.x.toFixed(1)} z ${this.player.eye.z.toFixed(1)}`,
    }))) {
      const q = this.quality, slow = this.diag.frameMs > q.targetMs * 1.18 && this.adaptive.scale <= q.minScale + 0.03;
      // Ниже LOW профиля нет: если не хватает и его при наименьшем разрешении, первым уходит зеркальный проход.
      if (q.name === 'low' && this.strain < 6) this.strain = slow ? this.strain + 1 : 0;
      const auto = this.settings.values.profile === 'auto' && !this.settings.values.triangles; // с ограничением скорость держит круг, а качество остаётся
      if (auto) this.auto.sample(q.name, this.diag.frameMs, this.adaptive.scale);
      this.adaptive.settled = !auto || this.auto.settled(q.name);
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
    const c = this.camera, h = this.head, v = this.freeView, u = this.light;
    const yaw = v ? v.yaw : this.input.yaw, pitch = v ? v.pitch : this.input.pitch + h.pitch;
    c.rotation.set(pitch, yaw, v ? 0 : h.roll, 'YXZ');
    if (v) c.position.copy(v.p);
    else c.position.copy(this.player.eye).add(new Vector3(Math.cos(yaw) * h.offsetX, h.offsetY, -Math.sin(yaw) * h.offsetX));
    c.updateMatrixWorld();
    c.getWorldDirection(this.fwd);
    u.uTime.value = this.time;
    if (this.exposureMap) this.host.gl.toneMappingExposure = this.def.exposure * this.exposureMap.update(c.position.x, c.position.z, yaw, pitch, v || this.frames === 0 ? 1e3 : dt);
    u.uCam.value.copy(c.position);
    const q = this.quality, gl = this.host.gl;
    const shade = this.circle.shadow(q.shadowRadius);
    this.sun.setRadius(q, shade);
    this.sun.follow(c.position, this.fwd, q.shadowEveryN);
    this.world.animate(dt, c.position);
    const w = this.reflection ? this.world.waterPlane(c.position.x, c.position.z, this.fwd, this.strain < 6 ? q.reflectionReach : 0) : null;
    const mirror = w && w.near > 0 && (this.frames % q.reflectionEveryN === 0 || v) ? w : null; // при обычной ходьбе лужа терпит обновление через кадр
    this.world.mirrorY = mirror ? mirror.y : null;
    this.world.circle = this.circle.reach; this.world.ease = this.circle.ease;
    this.circle.follow(c.position);
    this.world.update(c, new Vector3(u.uNear.value.x, 0, u.uNear.value.y), q.shadowMapSize ? shade : 0, this.sun.box);
    gl.info.reset();
    if (this.reflection && w && (mirror || w.near <= 0)) this.reflection.render(gl, this.scene, c, w.y, w.near);
    gl.render(this.scene, c);
    this.circle.update(dt, gl.info.render.triangles);
    this.frames++;
  }
}

function label(url: string): string {
  if (/\.ktx2$/.test(url)) return 'Материалы и поверхности';
  if (/\.glb$/.test(url)) return 'Здания, деревья и предметы';
  if (/\.hdr$|light|probe/.test(url)) return 'Свет и небо';
  return 'Данные квартала';
}

export function fatal(ui: HTMLElement, e: unknown): void {
  const msg = e instanceof Error ? `${e.message}` : String(e);
  if (e instanceof Error && e.name === 'UnsupportedError' || /WebGL/.test(msg)) {
    showFailure(ui, 'Устройство не поддерживает нужную графику', 'Для прогулки нужен WebGL 2. Обновите Android System WebView или браузер и включите аппаратное ускорение.', msg);
  } else showFailure(ui, 'Не удалось загрузить квартал', 'Проверьте, что файлы приложения установлены полностью, и запустите его заново.', msg);
}

