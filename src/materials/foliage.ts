import {
  Color, DoubleSide, MeshDepthMaterial, MeshStandardMaterial, RGBADepthPacking, ShaderChunk, Vector4,
  type IUniform, type Texture, type WebGLProgramParametersWithUniforms,
} from 'three';
import { LIGHT_PARS, must, patchLighting } from './lighting';
import type { SurfaceShared } from './surface';

export interface FoliageSpec {
  name: string;
  color: Texture;          // RGB + альфа
  normal?: Texture;
  kind: 'tree' | 'grass' | 'litter';
  tint?: number;
  transmission?: number;   // цвет просвета листа
  alphaTest?: number;
  roughness?: number;
  sway?: number;
  a2c?: boolean;
}

/**
 * Ветер в вершинном шейдере. paint: R затенение кроны, G фаза ветки, B подвижность листа, A вариация.
 * Ствол, ветка и лист колеблются на разных частотах; фаза зависит от положения растения.
 */
const WIND = /* glsl */ `
attribute vec4 paint;
uniform float uTime;
uniform vec4 uWind;
uniform float uSway;
uniform vec4 uFade; // xy — центр, z — начало исчезновения, w — конец
vec3 windOffset(vec3 p, vec3 origin, float h) {
  float ph = dot(origin.xz, vec2(0.37, 0.51));
  float gust = 0.55 + 0.45 * sin(uTime * 0.31 + ph * 0.6) * sin(uTime * 0.17 + ph * 0.23 + 1.3);
  float amp = uWind.z * gust;
  float trunk = h * h * 0.00042 * (sin(uTime * 0.83 + ph) + 0.45 * sin(uTime * 1.71 + ph * 1.7));
  float branch = paint.b * 0.030 * sin(uTime * (1.9 + paint.g * 1.4) + paint.g * 23.0 + ph);
  float leaf = paint.b * 0.011 * sin(uTime * (6.1 + paint.g * 4.7) + dot(p, vec3(7.1, 5.3, 6.7)));
  vec3 d = vec3(uWind.x, 0.0, uWind.y) * (trunk + branch);
  d += vec3(leaf, (branch * 0.45 + leaf) , -leaf * 0.7);
  return d * amp * uSway;
}
`;
const APPLY = (grass: boolean): string => /* glsl */ `
#include <begin_vertex>
{
  #ifdef USE_INSTANCING
    vec3 origin = (modelMatrix * vec4(instanceMatrix[3].xyz, 1.0)).xyz;
    mat3 im = mat3(instanceMatrix);
    float sc = length(im[1]);
  #else
    vec3 origin = vec3(0.0); mat3 im = mat3(1.0); float sc = 1.0;
  #endif
  ${grass ? 'float fd = distance(origin.xz, uFade.xy); float keep = 1.0 - smoothstep(uFade.z, uFade.w, fd + fract(origin.x * 7.31) * (uFade.w - uFade.z) * 0.6); transformed *= keep;' : ''}
  vec3 off = windOffset(position, origin, position.y * sc);
  transformed += (transpose(im) * off) / (sc * sc);
}
`;

export interface FoliageMaterials { main: MeshStandardMaterial; depth: MeshDepthMaterial; fade: Vector4 }

export function createFoliage(spec: FoliageSpec, sh: SurfaceShared): FoliageMaterials {
  const fade = new Vector4(0, 0, 1e5, 2e5);
  const grass = spec.kind !== 'tree';
  const wind: Record<string, IUniform> = { uSway: { value: spec.sway ?? 1 }, uFade: { value: fade }, uTime: sh.light.uTime, uWind: sh.light.uWind };
  const mat = new MeshStandardMaterial({
    name: spec.name, map: spec.color, side: DoubleSide, alphaTest: spec.alphaTest ?? 0.42,
    roughness: spec.roughness ?? 0.64, metalness: 0, color: new Color(spec.tint ?? 0xffffff),
  });
  if (spec.normal) { mat.normalMap = spec.normal; mat.normalScale.set(1, 1); }
  mat.alphaToCoverage = spec.a2c ?? true;
  mat.envMapIntensity = 0.30;
  mat.defines = { ...mat.defines, FOLIAGE: 1, LEAF_BIAS: spec.kind === 'tree' ? '-1.1' : '-0.5', LIT_PROBE: 1, SUN_TAPS: sh.sunTaps };
  const trans = new Color(spec.transmission ?? 0x9db83a);
  mat.onBeforeCompile = (s: WebGLProgramParametersWithUniforms) => {
    Object.assign(s.uniforms, sh.light, wind, { uTrans: { value: trans } });
    s.vertexShader = must(s.vertexShader, '#include <common>', `#include <common>\nvarying vec3 vWPos; varying vec4 vPaint; varying float vVar;\n${WIND}`);
    s.vertexShader = must(s.vertexShader, '#include <begin_vertex>', APPLY(grass));
    s.vertexShader = must(s.vertexShader, '#include <project_vertex>', /* glsl */ `#include <project_vertex>
      { vec4 wp = vec4(transformed, 1.0); vVar = 0.5;
        #ifdef USE_INSTANCING
          wp = instanceMatrix * wp; vVar = fract(instanceMatrix[3].x * 3.17 + instanceMatrix[3].z * 5.71);
        #endif
        vWPos = (modelMatrix * wp).xyz; vPaint = paint; }`);
    let f = s.fragmentShader;
    f = must(f, '#include <common>', `#include <common>\nvarying vec4 vPaint; varying float vVar; uniform vec3 uTrans;\n${LIGHT_PARS}`);
    f = must(f, '#include <map_fragment>', /* glsl */ `
      // Берём mip на уровень резче: сглаживание краёв даёт MSAA, а листья не слипаются в одно пятно.
      vec4 leaf = texture2D(map, vMapUv, LEAF_BIAS);
      vec3 hue = mix(vec3(0.84, 0.93, 0.86), vec3(1.18, 1.06, 0.84), vPaint.a * 0.65 + vVar * 0.35);
      diffuseColor.rgb *= leaf.rgb * hue; diffuseColor.a *= leaf.a;
      float surfaceAO = vPaint.r; float surfaceSunOcclusion = mix(0.55, 1.0, vPaint.r); float specularOpen = 0.0;
      vec3 leafTransmission = leaf.rgb * uTrans * 2.1 * mix(0.6, 1.0, vPaint.r);`);
    s.fragmentShader = patchLighting(f, (n) => ShaderChunk[n as keyof typeof ShaderChunk]);
  };
  mat.customProgramCacheKey = () => `foliage:${grass}:${!!spec.normal}:${sh.sunTaps}`;

  const depth = new MeshDepthMaterial({ depthPacking: RGBADepthPacking, map: spec.color, alphaTest: (spec.alphaTest ?? 0.42) * 0.9, side: DoubleSide });
  depth.onBeforeCompile = (s: WebGLProgramParametersWithUniforms) => {
    Object.assign(s.uniforms, wind);
    s.vertexShader = must(s.vertexShader, '#include <common>', `#include <common>\n${WIND}`);
    s.vertexShader = must(s.vertexShader, '#include <begin_vertex>', APPLY(grass));
  };
  depth.customProgramCacheKey = () => `foliage-depth:${grass}`;
  return { main: mat, depth, fade };
}
