import {
  BackSide, BufferAttribute, BufferGeometry, DataTexture, DataUtils, DoubleSide, FloatType, FrontSide, GLSL3, HalfFloatType, IntType, InterleavedBuffer, InterleavedBufferAttribute, LinearFilter, Mesh, NearestFilter,
  RGBAFormat, RGBAIntegerFormat, RGFormat, RawShaderMaterial, RedFormat, Scene, SphereGeometry, UnsignedByteType, UnsignedIntType, Vector2, Vector3, Vector4, type IUniform, type PerspectiveCamera, type PixelFormat, type Side, type Texture, type WebGLRenderer,
} from 'three';
import type { QualityProfile } from '../perf/Quality';
import { GLASS_FRAG, GLASS_VERT } from '../materials/glass';
import { CROWN_FRAG, CROWN_VERT } from '../materials/crown';
import { FRAG, VERT } from '../materials/glsl';
import { GRASS_FRAG, GRASS_VERT } from '../materials/grass';
import { GROUND_FRAG, GROUND_VERT } from '../materials/ground';
import { LEAF_FRAG, LEAF_VERT, WOOD_FRAG, WOOD_VERT } from '../materials/leaf';
import { LITTER_FRAG, LITTER_VERT } from '../materials/litter';
import { PROP_FRAG, PROP_VERT } from '../materials/prop';
import { SKY_FRAG, SKY_VERT, WIRE_FRAG, WIRE_VERT } from '../materials/sky';
import { WALL_FRAG, WALL_VERT } from '../materials/wall';
import { ArrayTexture } from '../render/ArrayTexture';
import { Batch } from '../render/Batch';
import type { Assets } from '../resources/Assets';
import { Cull } from './Cull';
import { Pages } from './Pages';
import { BLADES, LEVEL_AT, PER_BLADE, turfGeometry } from './turf';
import type { WorldDef } from './types';

type Range = [number, number];
interface Chunk { id: number; box: number[]; o: [number, number, number]; lod: Range[] }
interface ChunkSet { verts: number; indices: number; chunks: Chunk[] }
export interface TreeVariant { id: number; leaf: number; n: number; lo: [number, number, number]; ext: number; wood: Range[]; k: number; r: number; rc: number; h: number; y: number }
interface TreeInst { v: number; at: number; m: number[]; c: [number, number, number] }
interface Baked {
  ground: { verts: number; tiles: number[][] };
  walls: { verts: number; pages: number[][] };
  pages: { ground: number; walls: number; groundScale: number; wallScale: number };
  sky: { scale: number; low: [number, number, number]; high: [number, number, number] };
  props: ChunkSet; cars: ChunkSet; propLayers: number;
  trees: { width: number; leafRows: number; lightRows: number; off: Record<string, Range>; woodVerts: number; variants: TreeVariant[]; inst: TreeInst[] };
  glass: { verts: number; chunks: number[][] };
  env: { at: number[][]; cars: number };
  wires: { verts: number; indices: number };
  fans: { v: number[]; i: number[]; at: number[][] };
  /** Снимки пород и карты света: столбцы, ряды, сторон, первый слой — у деревьев и у кустов; first — первый снимок каждой породы. */
  crowns: { size: [number, number]; levels: number; layers: number; lightSize: number; lightLayers: number; shots: Array<[number, number, number, number]>; first: number[] };
  litter: { count: number; cells: number[][]; cols: number; step: number; side: number };
  turf: { dims: [number, number]; hdims: [number, number] };
}
export interface Tree { x: number; y: number; z: number; s: number; q: [number, number, number, number]; v: TreeVariant; light: number; c: [number, number, number]; box: [number, number, number, number, number, number]; bush: boolean; id: number; card: Card }

/** Снимок дерева: половина ширины, низ и верх от корня, номера первых кадров рисунка и света, поворот и наклон ствола. */
export interface Card { hw: number; lo: number; hi: number; shot: number; light: number; yaw: number; lean: [number, number] }
/** Откуда снимали: высота глаз и расстояние. Рамка учитывает, что ближние ветки выглядят крупнее. */
export const SHOT = { eye: 1.66, tree: 30, bush: 14 } as const;
export function card(r: number, h: number, bush: boolean): Pick<Card, 'hw' | 'lo' | 'hi'> {
  const S = bush ? SHOT.bush : SHOT.tree, k = S / (S - r);
  return { hw: r * k * 1.03, lo: Math.min(-0.12, SHOT.eye - (SHOT.eye + 0.05) * k), hi: Math.max(SHOT.eye + (h - SHOT.eye) * k, h) * 1.07 };
}

/** Одинаковый набор кусков для обычного кадра и для отражения: геометрия общая, шейдер отражения проще. */
export interface Pass { ground: Batch[]; walls: Batch[]; props: Batch; cars: Batch; glass: Batch; leaves: Batch; rich: Batch | null; wood: Batch; crowns: Batch }

const ENV = 512;
/** Сторона карты теней машины, м — как в tools/bake/props.py. */
const CAR_SPAN = 5.6;
const NAMES = new Map([[GROUND_VERT, 'ground'], [WALL_VERT, 'wall'], [PROP_VERT, 'prop'], [GLASS_VERT, 'glass'], [LEAF_VERT, 'leaf'], [WOOD_VERT, 'wood'], [GRASS_VERT, 'grass'], [LITTER_VERT, 'litter'], [SKY_VERT, 'sky'], [WIRE_VERT, 'wire'], [CROWN_VERT, 'crown']]);

export class World {
  readonly scene = new Scene();
  readonly mirror = new Scene();
  readonly uniforms: Record<string, IUniform> = {
    uCam: { value: new Vector3() }, uHazeK: { value: 1 / 1500 }, uHaze: { value: new Vector3() }, uMirrorY: { value: 0 }, uTime: { value: 0 }, uExposure: { value: 2.6 },
    uSunDir: { value: new Vector3() }, uSunRad: { value: new Vector3() }, uInvRes: { value: new Vector2(1, 1) }, uAxes: { value: new Vector4() }, uReflect: { value: null as Texture | null },
    uSkyLow: { value: new Vector3() }, uSkyHigh: { value: new Vector3() }, uSkyScale: { value: 1 }, uGroundScale: { value: 1 }, uWallScale: { value: 1 }, uGrassReach: { value: 9 }, uWorld: { value: new Vector4() },
  };
  pages!: Pages;
  /** Множитель подробности дали и травы: им регулятор держит время кадра. Вблизи десяти метров ничего не меняет. */
  detail = 1;
  visibleObjects = 0;
  /** Машина, которую не рисуем: карту её отражений снимаем изнутри неё. */
  hideCar = -1;
  private main!: Pass;
  private mir!: Pass;
  private grass!: Batch;
  private litter!: Batch;
  /** Собирает проход со своим вариантом шейдеров: обычный, отражение, съёмка (Capture.ts). */
  pass!: (s: Scene, mode: string) => Pass;
  private cull: Cull;
  private baked!: Baked;
  private trees: Tree[] = [];
  private lawns: Array<{ x: number; z: number; y0: number; y1: number; tx: number; tz: number; k: number; tile: number; turn: number }> = [];
  private sorted = new Vector3(1e6, 0, 0);
  private arrays: Array<{ t: ArrayTexture; load: () => Promise<ArrayBuffer> }> = [];
  private water: Uint8Array | null = null;
  private bytes = 0;
  private wish: Array<{ p: number; d: number }> = [];

  constructor(private def: WorldDef, private r: WebGLRenderer, private assets: Assets, private q: QualityProfile) {
    this.cull = new Cull((def.blocks ?? []).slice(0, 6));
  }

  get fans(): Baked['fans'] { return this.baked.fans; }
  get memory(): number { return this.bytes + this.pages.bytes; }

  async load(): Promise<void> {
    const A = this.assets, bin = (f: string): Promise<ArrayBuffer> => A.binary('v3/' + f);
    const B = (this.baked = await A.json<Baked>('v3/v3.json')), u = this.uniforms;
    (u['uSunDir']!.value as Vector3).set(...this.def.sun.dir).normalize();
    (u['uSunRad']!.value as Vector3).set(8.0, 6.84, 5.49).multiplyScalar(1 / Math.PI);
    (u['uSkyLow']!.value as Vector3).set(...B.sky.low); (u['uSkyHigh']!.value as Vector3).set(...B.sky.high); (u['uHaze']!.value as Vector3).set(...B.sky.low).multiplyScalar(0.8);
    u['uSkyScale']!.value = B.sky.scale; u['uGroundScale']!.value = B.pages.groundScale; u['uWallScale']!.value = B.pages.wallScale;
    const b = this.def.bounds; (u['uWorld']!.value as Vector4).set(b.min[0], b.min[2], 1 / (b.max[0] - b.min[0]), 1 / (b.max[2] - b.min[2]));

    const [ground, walls, props, cars, trees, glass, far, sky, propTex, rooms, env, fine, wires, turf, crowns, crownLight, litter, water] = await Promise.all([
      bin('ground.bin'), bin('walls.bin'), bin('props.bin'), bin('cars.bin'), bin('trees.bin'), bin('glass.bin'), bin('far.bin'), bin('sky.bin'), bin('prop_tex.bin'), bin('rooms.bin'), bin('env.bin'), bin('fine.bin'), bin('wires.bin'), bin('turf.bin'), bin('crowns.bin'), bin('crown_light.bin'), bin('litter.bin'),
      A.binary(this.def.water.file),
    ]);
    this.water = new Uint8Array(water);
    const q = this.q;
    this.pages = new Pages(this.r, B.pages.ground, B.pages.walls, q.groundLayers, q.wallLayers, q.anisotropy, (p) => A.raw(`v3/pages/${p}.bin`));
    this.pages.setFar(new Uint8Array(far));
    const T = B.trees, off = (k: string): Range => T.off[k]!, part = (k: string): ArrayBuffer => trees.slice(off(k)[0], off(k)[0] + off(k)[1]);
    const arr = (file: string, d: ArrayBuffer, size: number, levels: number, layers: number, o: ConstructorParameters<typeof ArrayTexture>[4] = {}): ArrayTexture => {
      const t = new ArrayTexture(this.r, size, levels, layers, o), data = new Uint8Array(d), one = data.length / layers;
      for (let i = 0; i < layers; i++) t.upload(i, data.subarray(i * one, (i + 1) * one));
      this.arrays.push({ t, load: file === 'litter' ? () => bin('litter.bin').then((b) => b.slice(B.litter.count * 48)) : file === 'atlas' ? () => bin('trees.bin').then((b) => b.slice(off('atlas')[0], off('atlas')[0] + off('atlas')[1])) : () => bin(file) }); this.bytes += t.bytes; return t;
    };
    u['uSky'] = { value: arr('sky.bin', sky, 2048, 9, 1, { codec: 'srgb', wrap: 'repeat' }).tex };
    u['uProps'] = { value: arr('prop_tex.bin', propTex, 1024, 8, B.propLayers, { codec: 'srgb', wrap: 'repeat', aniso: q.anisotropy }).tex };
    u['uRooms'] = { value: arr('rooms.bin', rooms, ENV, 7, 24, { codec: 'srgb', aniso: 2 }).tex };
    u['uEnv'] = { value: arr('env.bin', env, ENV, 7, B.env.at.length).tex };
    u['uFine'] = { value: arr('fine.bin', fine, 1024, 8, 4, { wrap: 'repeat', aniso: q.anisotropy }).tex };
    u['uAtlas'] = { value: arr('atlas', part('atlas'), 1024, 5, 1, { codec: 'srgb' }).tex };
    const data = (a: Uint8Array<ArrayBuffer> | Uint16Array<ArrayBuffer> | Uint32Array<ArrayBuffer> | Float32Array<ArrayBuffer>, w: number, h: number, fmt: PixelFormat, type: DataTexture['type'], name: string, linear = false): void => {
      const t = new DataTexture(a, w, h, fmt, type); t.minFilter = t.magFilter = linear ? LinearFilter : NearestFilter; t.unpackAlignment = 1; t.needsUpdate = true; this.bytes += a.byteLength; u[name] = { value: t };
      if (name === 'uLeaf') t.internalFormat = 'RGBA32UI';
    };
    u['uCrowns'] = { value: arr('crowns.bin', crowns, B.crowns.size[0], B.crowns.levels, B.crowns.layers, { height: B.crowns.size[1] }).tex };
    u['uCrownLight'] = { value: arr('crown_light.bin', crownLight, B.crowns.lightSize, 1, B.crowns.lightLayers).tex };
    u['uShots'] = { value: B.crowns.shots.map((q) => new Vector4(...q)) };
    u['uCut'] = { value: this.r.getContext().getContextAttributes()?.antialias && (this.r.getContext().getParameter(this.r.getContext().SAMPLES) as number) > 1 ? 0.06 : 0.5 };
    data(new Uint32Array(part('leaf')), T.width, T.leafRows, RGBAIntegerFormat, UnsignedIntType, 'uLeaf');
    data(new Float32Array(part('shape')), 8, 40, RGBAFormat, FloatType, 'uShape');
    data(new Uint8Array(part('light'), 0, T.width * T.lightRows * 2), T.width, T.lightRows, RGFormat, UnsignedByteType, 'uTreeLight');
    const LN = B.litter, rows = Math.ceil(LN.count / 512), cells = new Float32Array(1536 * rows * 4); cells.set(new Float32Array(litter, 0, LN.count * 12));
    data(cells, 1536, rows, RGBAFormat, FloatType, 'uLitter'); u['uLitterGrid'] = { value: new Vector4(LN.cols, LN.step, LN.side, 10) };
    u['uLitterTex'] = { value: arr('litter', new Uint8Array(litter, LN.count * 48).slice().buffer, 1024, 5, 1, { height: 2048, codec: 'srgb', aniso: 4 }).tex };
    const [tw, th] = B.turf.dims, [hw, hh] = B.turf.hdims;
    data(new Uint8Array(turf, 0, tw * th * 2), tw, th, RGFormat, UnsignedByteType, 'uTurf', true);
    data(new Uint16Array(turf, tw * th * 2, hw * hh), hw, hh, RedFormat, HalfFloatType, 'uHeight', true);

    this.build(ground, walls, props, cars, glass, wires, part('woodV'), part('woodI'));
    let tn = 0, bn = 0;
    T.inst.forEach((i, id) => {
      const v = T.variants[i.v]!, [x, y, z, yaw, s, tx, tz] = i.m as [number, number, number, number, number, number, number], r = v.rc * 1.05 * s, bush = v.h < 4, c = card(v.rc * s, v.h * 1.04 * s, bush);
      this.trees.push({ x, y, z, s, q: quat(yaw, tx, tz), v, light: i.at, c: i.c, box: [x - r, y - 0.1, z - r, x + r, y + v.h * 1.04 * s, z + r], bush, id, card: { ...c, shot: B.crowns.first[i.v]!, light: (bush ? bn++ : tn++) * B.crowns.shots[bush ? 3 : 1]![2], yaw: yaw / (Math.PI * 2), lean: lean(quat(yaw, tx, tz)) } });
    });
  }

  private material(vert: string, frag: string, map: Record<string, IUniform>, defs: string[], side: Side): RawShaderMaterial {
    const mirror = defs.includes('MIRROR'), head = '#extension GL_ANGLE_multi_draw : enable\n' + defs.map((d) => `#define ${d}\n`).join('');
    const s: Side = side === DoubleSide ? DoubleSide : mirror ? BackSide : FrontSide; // перевёрнутый мир показывает изнанку
    return new RawShaderMaterial({ glslVersion: GLSL3, vertexShader: head + VERT + vert, fragmentShader: defs.map((d) => `#define ${d}\n`).join('') + FRAG + frag, uniforms: { ...this.uniforms, ...map }, side: s, alphaToCoverage: vert === CROWN_VERT && !mirror, name: [NAMES.get(vert) ?? 'x', ...defs].join('_') });
  }

  private batch(scene: Scene, geo: BufferGeometry, max: number, texels: number, order: number, vert: string, frag: string, map: Record<string, IUniform>, defs: string[] = [], side: Side = FrontSide): Batch {
    const u: Record<string, IUniform> = { ...map, uDraw: { value: null } }, b = new Batch(geo, this.material(vert, frag, u, defs, side), max, texels);
    u['uDraw']!.value = b.data; (b.material as RawShaderMaterial).uniforms['uDraw']!.value = b.data;
    b.renderOrder = order; b.visible = false; scene.add(b);
    return b;
  }

  private build(ground: ArrayBuffer, walls: ArrayBuffer, props: ArrayBuffer, cars: ArrayBuffer, glass: ArrayBuffer, wires: ArrayBuffer, woodV: ArrayBuffer, woodI: ArrayBuffer): void {
    const B = this.baked, P = this.pages, t = (x: ArrayTexture): IUniform => ({ value: x.tex });
    const G = this.geometry(ground, B.ground.verts, 16, [['position', 3, 'f32', 0], ['aInfo', 4, 'u8', 12]]);
    const W = this.geometry(walls, B.walls.verts, 16, [['position', 3, 'f32', 0], ['uv', 2, 'u16n', 12]]);
    const C = (b: ArrayBuffer, n: number): BufferGeometry => this.geometry(b, n, 24, [['aPos', 4, 'u16', 0], ['aNormal', 4, 'i8n', 8], ['aUv', 2, 'i16', 12], ['aTint', 4, 'u8n', 16], ['aLight', 4, 'u8n', 20]]);
    const PR = C(props, B.props.verts), CR = C(cars, B.cars.verts);
    const GL = this.geometry(glass, B.glass.verts, 32, [['position', 3, 'f32', 0], ['aNormal', 4, 'i8n', 12], ['aWin', 4, 'f16', 16], ['aRoom', 4, 'f16', 24]]);
    const wood = new Uint8Array(woodV.byteLength + woodI.byteLength); wood.set(new Uint8Array(woodV)); wood.set(new Uint8Array(woodI), woodV.byteLength);
    const WD = this.geometry(wood.buffer, B.trees.woodVerts, 20, [['position', 3, 'f32', 0], ['aUv', 2, 'i16', 12], ['aInfo', 4, 'u8i', 16]], woodV.byteLength);
    const most = Math.max(...B.trees.variants.map((v) => v.n)), rich = Math.max(...B.trees.variants.filter((v) => v.h < 4).map((v) => v.n));
    const L4 = pattern(most, 4, [0, 1, 2, 0, 2, 3]), L8 = pattern(rich, 8, [0, 1, 2, 0, 2, 4, 2, 3, 4, 0, 6, 7, 0, 4, 6, 4, 5, 6]);
    const quads = pattern(B.trees.inst.length, 4, [0, 1, 2, 0, 2, 3]);
    const nT = B.ground.tiles.length, nW = B.walls.pages.length, nI = B.trees.inst.length;
    this.pass = (s: Scene, mode: string): Pass => {
      const m = mode === 'MIRROR', d = mode ? [mode] : [], n = [...d, 'NEAR'];
      const far = { uPagesA: t(P.farA), uPagesB: t(P.farB) }, near = { uPagesA: t(P.nearA), uPagesB: t(P.nearB) };
      // Порядок — от вероятно близкого к дальнему: закрытые точки экрана не закрашиваются дважды.
      return {
        props: this.batch(s, PR, B.props.chunks.length, 1, 1, PROP_VERT, PROP_FRAG, {}, d),
        cars: this.batch(s, CR, B.cars.chunks.length, 2, 2, PROP_VERT, PROP_FRAG, {}, [...d, 'CAR']),
        wood: this.batch(s, WD, nI, 5, 3, WOOD_VERT, WOOD_FRAG, {}, d),
        rich: m ? null : this.batch(s, L8, 24, 5, 4, LEAF_VERT, LEAF_FRAG, {}, ['RICH'], DoubleSide),
        leaves: this.batch(s, L4, nI, 5, 5, LEAF_VERT, LEAF_FRAG, {}, d, DoubleSide),
        walls: m ? [this.batch(s, W, nW, 1, 6, WALL_VERT, WALL_FRAG, far, d)] : [this.batch(s, W, nW, 1, 6, WALL_VERT, WALL_FRAG, near, n), this.batch(s, W, nW, 1, 9, WALL_VERT, WALL_FRAG, far, d)],
        crowns: this.batch(s, quads, nI, 3, 6.5, CROWN_VERT, CROWN_FRAG, {}, d, DoubleSide),
        glass: this.batch(s, GL, B.glass.chunks.length, 1, 7, GLASS_VERT, GLASS_FRAG, {}, d),
        ground: m ? [] : [this.batch(s, G, nT, 1, 8, GROUND_VERT, GROUND_FRAG, near, n), this.batch(s, G, nT, 1, 10, GROUND_VERT, GROUND_FRAG, far, d)],
      };
    };
    this.main = this.pass(this.scene, ''); this.mir = this.pass(this.mirror, 'MIRROR');
    this.patches();
    this.grass = this.batch(this.scene, turfGeometry(), 420, 2, 4.5, GRASS_VERT, GRASS_FRAG, { uPagesA: t(P.farA) }, [], DoubleSide);
    const strip: number[] = []; for (let j = 0; j < 3; j++) for (let i = 0; i < 2; i++) { const q = j * 3 + i; strip.push(q, q + 1, q + 4, q, q + 4, q + 3); }
    this.litter = this.batch(this.scene, pattern(Math.max(...B.litter.cells.map((c) => c[5]!)), 12, strip), 48, 1, 4.7, LITTER_VERT, LITTER_FRAG, {}, [], DoubleSide);
    for (const [s, m] of [[this.scene, false], [this.mirror, true]] as const) {
      const sky = new Mesh(dome(), this.material(SKY_VERT, SKY_FRAG, {}, m ? ['MIRROR'] : [], DoubleSide));
      sky.renderOrder = 20; sky.frustumCulled = false; (sky.material as RawShaderMaterial).depthWrite = false; s.add(sky);
    }
    const wg = new BufferGeometry(), wf = new InterleavedBuffer(new Float32Array(wires, 0, B.wires.verts * 6), 6);
    wg.setAttribute('position', new InterleavedBufferAttribute(wf, 3, 0)); wg.setAttribute('normal', new InterleavedBufferAttribute(wf, 3, 3));
    wg.setIndex(new BufferAttribute(new Uint32Array(wires, B.wires.verts * 24, B.wires.indices), 1));
    const wire = new Mesh(wg, this.material(WIRE_VERT, WIRE_FRAG, {}, [], DoubleSide)); (wire.material as RawShaderMaterial).transparent = true; (wire.material as RawShaderMaterial).depthWrite = false;
    wire.renderOrder = 30; wire.frustumCulled = false; this.scene.add(wire);
  }

  /** Разбирает чередующиеся вершины файла на атрибуты. Half float превращаем в обычные числа: Float16Array есть не в каждом WebView. */
  private geometry(b: ArrayBuffer, verts: number, stride: number, attrs: Array<[string, number, 'f32' | 'u8' | 'u8i' | 'u8n' | 'i8n' | 'u16' | 'u16n' | 'i16' | 'f16', number]>, indexAt = verts * stride): BufferGeometry {
    const g = new BufferGeometry(), size = { f32: 4, u8: 1, u8i: 1, u8n: 1, i8n: 1, u16: 2, u16n: 2, i16: 2, f16: 2 } as const, len = verts * stride;
    for (const [name, n, type, at] of attrs) {
      const s = size[type], src = s === 4 ? new Float32Array(b, 0, len / 4) : type === 'i8n' ? new Int8Array(b, 0, len) : s === 1 ? new Uint8Array(b, 0, len) : type === 'i16' ? new Int16Array(b, 0, len / 2) : new Uint16Array(b, 0, len / 2);
      const half = type === 'f16', out = half ? new Float32Array(verts * n) : new (src.constructor as new (n: number) => typeof src)(verts * n), step = stride / s, from = at / s;
      for (let v = 0; v < verts; v++) for (let k = 0; k < n; k++) { const x = src[v * step + from + k]!; out[v * n + k] = half ? DataUtils.fromHalfFloat(x) : x; }
      const a = new BufferAttribute(out, n, type.endsWith('n'));
      if (type === 'u8i') a.gpuType = IntType;
      g.setAttribute(name, a); this.bytes += out.byteLength;
    }
    const idx = new Uint32Array(b.slice(indexAt)); g.setIndex(new BufferAttribute(idx, 1)); this.bytes += idx.byteLength;
    return g;
  }

  /** Наполняет кадр. mirrorY — уровень воды для прохода отражения, null — обычный кадр. */
  update(cam: PerspectiveCamera, mirrorY: number | null, P: Pass = mirrorY === null ? this.main : this.mir): void {
    const m = mirrorY !== null, C = this.cull, B = this.baked, D = this.detail * this.q.detail, e = cam.position;
    C.set(cam, mirrorY);
    const wish = this.wish; if (!m) { wish.length = 0; this.visibleObjects = 0; }
    const all = [P.props, P.cars, P.wood, P.leaves, P.crowns, P.glass, ...P.walls, ...P.ground, ...(P.rich ? [P.rich] : []), ...(m ? [] : [this.grass, this.litter])];
    for (const b of all) b.begin();

    if (!m) B.ground.tiles.forEach((t, i) => {
      const [x, z, s, y0, y1] = t as [number, number, number, number, number], d = C.dist(x, y0, z, x + s, y1, z + s);
      const reach = s * 2.7 * this.q.pageReach;
      if (d < reach) wish.push({ p: i, d: d / this.q.pageReach - (C.box(x, y0 - 0.2, z, x + s, y1 + 0.2, z + s) ? 3 : 0) });
      if (!C.box(x, y0, z, x + s, y1, z + s)) return;
      const l = this.pages.layer[i]!, b = P.ground[l >= 0 && d < reach * 1.1 ? 0 : 1]!, k = d < 14 * this.q.lod ? 5 : 7, o = b.put(t[k]!, t[k + 1]!);
      if (o >= 0) put(b.rows, o, x, z, 1 / s, b === P.ground[0] ? l : i);
    });
    if (!m && P === this.main) { this.grow(C); this.strew(C); }
    const ng = B.pages.ground;
    B.walls.pages.forEach((w, i) => {
      const [x0, y0, z0, x1, y1, z1, nx, , nz, s, first, count] = w as number[] as [number, number, number, number, number, number, number, number, number, number, number, number];
      const front = nx * (e.x - (x0 + x1) / 2) + nz * (e.z - (z0 + z1) / 2) > -1.2; // стена спиной к нам
      if (!front) return;
      const d = C.dist(x0, y0, z0, x1, y1, z1), reach = s * 2.5 * this.q.pageReach, seen = C.box(x0, y0, z0, x1, y1, z1);
      if (!m && d < reach) wish.push({ p: ng + i, d: d / this.q.pageReach / (s > 6 ? 2 : 1) - (seen ? 3 : 0) });
      if (!seen) return;
      const l = m ? -1 : this.pages.layer[ng + i]!, b = P.walls[l >= 0 && d < reach * 1.1 ? 0 : P.walls.length - 1]!, o = b.put(first, count);
      if (o >= 0) put(b.rows, o, m || b === P.walls[1] ? ng + i : l, s / 0.5, 0, 0);
    });
    const lods = m ? [0, 5, 16, 40] : [9, 22, 48, 1e9];
    for (const [b, set] of [[P.props, B.props], [P.cars, B.cars]] as const) for (const c of set.chunks) {
      const x = c.box as [number, number, number, number, number, number];
      if (!C.box(...x) || (b === P.cars && c.id === this.hideCar)) continue;
      const d = C.dist(...x) / (this.q.lod * Math.sqrt(D)); let l = 0; while (l < 3 && d > lods[l]!) l++;
      const [f, n] = c.lod[l]!, o = b.put(f, n);
      if (o >= 0) put(b.rows, o, c.o[0], c.o[1], c.o[2], b === P.cars ? c.id : 0);
      if (o >= 0 && b === P.cars) put(b.rows, o + 4, (x[0] + x[3]) / 2, (x[1] + x[4]) / 2, (x[2] + x[5]) / 2, CAR_SPAN);
      if (!m) this.visibleObjects++;
    }
    for (const g of B.glass.chunks) if (C.box(...(g as [number, number, number, number, number, number]))) P.glass.put(g[6]!, g[7]!);
    if (!m && Math.hypot(e.x - this.sorted.x, e.z - this.sorted.z) > 1.5) { this.sorted.copy(e); this.trees.sort((a, b) => Math.hypot(a.x - e.x, a.z - e.z) - Math.hypot(b.x - e.x, b.z - e.z)); }
    for (const t of this.trees) {
      if (!C.box(...t.box)) continue;
      const d = C.dist(...t.box), v = t.v, k = Math.sqrt(D), far = (t.bush ? 10 : 17) * k * (m ? 0.5 : 1), band = far * 0.2;
      if (!m) this.visibleObjects++;
      // За границей стоит снимок; в переходной полосе он проявляется раньше, чем редеют листья.
      const show = Math.min(1, Math.max(0, (d - far + band) / band));
      if (show > 0) this.photo(P.crowns, t, show);
      if (d > far + band) continue;
      const near = (t.bush ? 3.6 : 8) * k * (m ? 0.35 : 1), leave = Math.min(1, Math.max(0, (far + band - d) / band));
      // Чем дальше, тем меньше листьев и тем они крупнее: площадь кроны на экране та же.
      const f = Math.min(1, Math.pow(near / Math.max(d, 0.01), 1.35)), n = Math.max(t.bush ? 60 : 260, Math.round(v.n * f)), size = Math.min(3, Math.sqrt(v.n / n)), shown = Math.max(8, Math.round(n * leave));
      const tall = P.rich && t.bush && d < 4.5 * k, b = tall ? P.rich! : P.leaves, o = b.put(0, shown * (tall ? 18 : 6));
      if (o >= 0) this.plant(b, o, t, v.leaf, t.light + v.k, size, shown);
      let l = d < 6 * this.q.lod ? 0 : d < 15 * this.q.lod ? 1 : 2; if (m) l = 2; if (t.bush && l === 0 && d > 2.2) l = 1;
      const [first, count] = v.wood[l]!, w = P.wood.put(first, count);
      if (w >= 0) this.plant(P.wood, w, t, 0, t.light, 1, 1);
    }
    for (const b of all) b.end();
    if (!m) { wish.sort((a, b) => a.d - b.d); this.pages.want(wish.map((w) => w.p)); this.pages.pump(); }
  }

  private plant(b: Batch, o: number, t: Tree, base: number, light: number, size: number, n: number): void {
    const r = b.rows, v = t.v;
    put(r, o, t.x, t.y, t.z, t.s); put(r, o + 4, ...t.q); put(r, o + 8, v.lo[0], v.lo[1], v.lo[2], v.ext); put(r, o + 12, base, light, size, n); put(r, o + 16, t.c[0], t.c[1], t.c[2], t.bush ? 0.4 : 0.5);
  }

  /** Точки, из которых сняты карты окружения: сначала машины, потом участки фасадов. */
  get probes(): Array<{ at: number[]; car: number }> { return this.baked.env.at.map((at, i) => ({ at, car: i < this.baked.env.cars ? i : -1 })); }
  get plantList(): readonly Tree[] { return this.trees; }

  /** Для съёмки: в проходе остаётся одно дерево со всеми листьями. */
  solo(P: Pass, t: Tree, straight = false): void {
    if (straight) t = { ...t, q: quat(t.card.yaw * Math.PI * 2, 0, 0) };
    const all = [P.props, P.cars, P.wood, P.leaves, P.crowns, P.glass, ...P.walls, ...P.ground, ...(P.rich ? [P.rich] : [])], v = t.v;
    for (const b of all) b.begin();
    const o = P.leaves.put(0, v.n * 6); if (o >= 0) this.plant(P.leaves, o, t, v.leaf, t.light + v.k, 1, v.n);
    const [first, count] = v.wood[0]!, w = P.wood.put(first, count); if (w >= 0) this.plant(P.wood, w, t, 0, t.light, 1, 1);
    for (const b of all) b.end();
  }

  private photo(b: Batch, t: Tree, show: number): void {
    const o = b.row(6), r = b.rows, c = t.card;
    if (o < 0) return;
    put(r, o, t.x, t.y, t.z, c.hw); put(r, o + 4, c.lo, c.hi, c.yaw, show + (t.bush ? 2 : 0)); put(r, o + 8, c.shot, c.light, c.lean[0], c.lean[1]);
  }

  /** Участки газона 2×2 м, где вообще что-то растёт: список готовится один раз. */
  private patches(): void {
    const t = (this.uniforms['uTurf']!.value as DataTexture).image as unknown as { data: Uint8Array; width: number; height: number }, w = this.uniforms['uWorld']!.value as Vector4;
    this.baked.ground.tiles.forEach((q, tile) => {
      const [x, z, s, y0, y1] = q as [number, number, number, number, number];
      for (let i = 0; i < s; i += 2) for (let j = 0; j < s; j += 2) {
        let best = 0;
        for (let k = 0; k < 144; k++) {
          const u = Math.floor((x + i + ((k % 12) + 0.5) / 6 - w.x) * w.z * t.width), v = Math.floor((z + j + (Math.floor(k / 12) + 0.5) / 6 - w.y) * w.w * t.height);
          if (u >= 0 && v >= 0 && u < t.width && v < t.height) best = Math.max(best, t.data[(v * t.width + u) * 2]!);
        }
        if (best > 20) this.lawns.push({ x: x + i, z: z + j, y0: y0 - 0.05, y1: y1 + 0.3, tx: x, tz: z, k: 1 / s, tile, turn: (Math.round(x * 3 + i * 7 + z * 5 + j * 11) % 4 + 4) % 4 });
      }
    });
  }

  /** Листья и окурки у ног: ячейки 4×4 м. */
  private strew(C: Cull): void {
    const R = 6 + 5 * Math.sqrt(this.detail * this.q.detail), b = this.litter; (this.uniforms['uLitterGrid']!.value as Vector4).w = R;
    for (const [x, z, y0, y1, first, n] of this.baked.litter.cells as Array<[number, number, number, number, number, number]>) {
      if (C.dist(x, y0, z, x + 4, y1, z + 4) > R || !C.box(x, y0, z, x + 4, y1 + 0.05, z + 4)) continue;
      const o = b.put(0, n * 36); if (o >= 0) b.rows[o] = first;
    }
  }

  private grow(C: Cull): void {
    const R = this.q.grassRadius * (0.5 + 0.5 * this.detail), b = this.grass, full = this.q.grassDensity * this.detail; this.uniforms['uGrassReach']!.value = R;
    for (const p of this.lawns) {
      const d = C.dist(p.x, p.y0, p.z, p.x + 2, p.y1, p.z + 2);
      if (d > R || !C.box(p.x, p.y0, p.z, p.x + 2, p.y1, p.z + 2)) continue;
      const l = d < 1.6 ? 0 : d < 4.5 ? 1 : 2, n = Math.max(24, Math.round(BLADES * Math.min(1, full * Math.pow(2.4 / Math.max(d, 2.4), 1.45)))), o = b.put(LEVEL_AT[l]!, n * PER_BLADE[l]!);
      if (o < 0) return;
      put(b.rows, o, p.x, p.z, [1, 0, -1, 0][p.turn]!, [0, 1, 0, -1][p.turn]!); put(b.rows, o + 4, p.tx, p.tz, p.k, p.tile);
    }
  }

  /** Треугольники и куски по видам — для диагностики и проверок. */
  report(mirror = false): Record<string, [number, number]> {
    const p = mirror ? this.mir : this.main, o: Record<string, [number, number]> = {}, a = (k: string, b: Batch | null | undefined): void => { if (b) o[k] = b.visible ? [Math.round(b.triangles), b._multiDrawCount] : [0, 0]; };
    a('предметы', p.props); a('машины', p.cars); a('стволы', p.wood); a('кусты', p.rich); a('листва', p.leaves); a('снимки', p.crowns); a('стёкла', p.glass); a('стены', p.walls[0]); a('стены вдали', p.walls[1]); a('земля', p.ground[0]); a('земля вдали', p.ground[1]);
    if (!mirror) a('трава', this.grass);
    return o;
  }

  get triangles(): number { const p = this.main; return [p.props, p.cars, p.wood, p.leaves, p.crowns, p.glass, ...p.walls, ...p.ground, ...(p.rich ? [p.rich] : []), this.grass, this.litter].reduce((a, b) => a + (b.visible ? b.triangles : 0), 0); }

/** После потери контекста массивы текстур перечитываются с диска: держать вторую копию в памяти телефона незачем. */
  async restore(): Promise<void> {
    this.pages.restore(); this.pages.setFar(new Uint8Array(await this.assets.binary('v3/far.bin')));
    await Promise.all(this.arrays.map(async ({ t, load }) => { t.create(); const d = new Uint8Array(await load()), n = d.length / t.layers; for (let i = 0; i < t.layers; i++) t.upload(i, d.subarray(i * n, (i + 1) * n)); }));
  }

  waterAt(x: number, z: number): number {
    const w = this.def.water;
    if (!this.water) return 0;
    const u = Math.floor((x - w.rect[0]) * w.rect[2] * w.dims[0]), v = Math.floor((z - w.rect[1]) * w.rect[3] * w.dims[1]);
    return u < 0 || v < 0 || u >= w.dims[0] || v >= w.dims[1] ? 0 : this.water[v * w.dims[0] + u]! / 255;
  }

  /** Уровень лужи, которая сейчас важнее всего для взгляда. */
  waterLevel(x: number, z: number, f: Vector3): number {
    let y = 0, best = 1e9;
    for (const [px, py, pz] of this.def.water.planes) {
      const dx = px - x, dz = pz - z, d = Math.hypot(dx, dz), cost = d < 3.5 || (dx * f.x + dz * f.z) / d > 0.25 ? d : 100 + d;
      if (cost < best) { best = cost; y = py; }
    }
    return y;
  }
}

function put(r: Float32Array, o: number, a: number, b: number, c: number, d: number): void { r[o] = a; r[o + 1] = b; r[o + 2] = c; r[o + 3] = d; }

/** Поворот YXZ, как у экземпляров в world.json. */
function quat(yaw: number, tx: number, tz: number): [number, number, number, number] {
  const c1 = Math.cos(tx / 2), s1 = Math.sin(tx / 2), c2 = Math.cos(yaw / 2), s2 = Math.sin(yaw / 2), c3 = Math.cos(tz / 2), s3 = Math.sin(tz / 2);
  return [s1 * c2 * c3 + c1 * s2 * s3, c1 * s2 * c3 - s1 * c2 * s3, c1 * c2 * s3 - s1 * s2 * c3, c1 * c2 * c3 + s1 * s2 * s3];
}

/** Куда уходит вершина ствола на каждый метр высоты. */
function lean([x, y, z, w]: [number, number, number, number]): [number, number] {
  const up = 1 - 2 * (x * x + z * z);
  return [(2 * (x * y - w * z)) / up, (2 * (y * z + w * x)) / up];
}

/** Общий список вершин для листьев и травинок: форма считается в шейдере из номера вершины. */
function pattern(n: number, step: number, p: number[]): BufferGeometry {
  const a = new Uint32Array(n * p.length);
  for (let i = 0, k = 0; i < n; i++) for (const q of p) a[k++] = i * step + q;
  const g = new BufferGeometry(); g.setIndex(new BufferAttribute(a, 1)); return g;
}

function dome(): BufferGeometry {
  const g = new SphereGeometry(1, 48, 20, 0, Math.PI * 2, 0, Math.PI * 0.56), p = g.getAttribute('position'), uv = g.getAttribute('uv');
  for (let i = 0; i < p.count; i++) {
    const row = Math.floor(i / 49), col = i % 49, phi = (col / 48) * Math.PI * 2 - Math.PI, th = (row / 20) * Math.PI * 0.56;
    p.setXYZ(i, Math.cos(phi) * Math.sin(th), Math.cos(th), Math.sin(phi) * Math.sin(th)); uv.setXY(i, col / 48, Math.min(0.997, th / (Math.PI / 2)));
  }
  return g;
}
