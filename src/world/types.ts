import type { ColliderSet } from '../physics/Physics';
import type { EmitterDef, SoundBank } from '../audio/AudioEngine';

type V3 = [number, number, number];
export interface ProtoDef {
  url: string;
  /** Доля высоты экрана, ниже которой включается следующий LOD. */
  lods: Array<{ node: string; screen: number }>;
  radius: number;
  height: number;
  shadowLod?: number;    // LOD для ближней тени
  sunLod?: number;       // LOD для статической карты солнца
  reflectLod?: number;
  minScreen?: number;    // мельче этого не рисуем совсем
  spin?: number;         // вращение вокруг своей оси Z, рад/с (вентиляторы)
}
export interface ScatterDef { proto: string; file: string; count: number; cell: number; radius: 'grass' | 'debris'; lodSplit?: number }
export interface StaticDef { url: string; id: string; box: [...V3, ...V3]; detailRadius?: number }
export interface ViewDef { name: string; p: V3; yaw: number; pitch: number; fov?: number }
export interface WorldDef {
  version: number;
  bounds: { min: V3; max: V3 };
  sun: { dir: V3; color: number; intensity: number; skyIntensity: number; skyRotation: number };
  exposure: number;
  /** Поправки экспозиции в 1/64 ступени: сетка xz и восемь направлений взгляда (tools/world/exposure.mjs). */
  exposureMap?: { file: string; cell: number };
  spawn: { p: V3; yaw: number; pitch: number };
  views: ViewDef[];
  statics: StaticDef[];
  protos: Record<string, ProtoDef>;
  /** Плоские массивы по 8 чисел: x y z yaw scale tiltX tiltZ вариация. */
  instances: Record<string, number[]>;
  scatter: ScatterDef[];
  light: {
    ground: { url: string; rect: [number, number, number, number]; scale: number };
    walls: { url: string; scale: number };
    probe: { url: string; dims: V3; min: V3; size: V3; scale: number };
    open: number;
  };
  masks: { ground: string; detail: string; walls: string };
  water: { file: string; dims: [number, number]; rect: [number, number, number, number]; planes: Array<[number, number, number]> };
  /** Высоты газона для подробного участка у ног: растр u16 + расстояние до кромки + сила рельефа + дёрн + плитка скана. */
  soil?: { file: string; dims: [number, number]; cell: number; origin: [number, number]; min: number; scale: number; scanSize: number };
  /** Дома в плане: центр xz, половины сторон, направление длинной стороны. */
  blocks?: number[][];
  pvs?: { file: string; cell: number; origin: [number, number]; dims: [number, number]; ids: string[] };
  colliders: ColliderSetJson;
  sounds: SoundBank;
  beds: string[];
  emitters: EmitterDef[];
  reflectionProbes: V3[];
  life?: { crowns: Array<{ x: number; z: number; top: number; r: number; ground: number }>; drips: Array<[number, number, number, number]> };
}
export interface ColliderSetJson { boxes: ColliderSet['boxes']; cylinders: ColliderSet['cylinders']; meshes: Array<{ file: string; vertices: number; indices: number; s: number }> }
