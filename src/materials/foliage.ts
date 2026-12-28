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
  cells?: number;          // атлас из cells × cells рисунков: какой достанется экземпляру, решает его место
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
  mat.defines = { ...mat.defines, FOLIAGE: 1, LIT_PROBE: 1, SUN_TAPS: sh.sunTaps, SUN_SOFT: spec.kind === 'tree' ? '2.4' : '1.3' };
  if (spec.kind === 'tree') mat.defines['CROWN'] = 1;
  if (spec.cells) mat.defines['CELLS'] = spec.cells.toFixed(1);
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
        #if defined(CELLS) && defined(USE_INSTANCING)
          vMapUv += floor(fract(vec2(instanceMatrix[3].x * 7.13 + instanceMatrix[3].z * 2.91, instanceMatrix[3].x * 1.37 + instanceMatrix[3].z * 9.73)) * CELLS) / CELLS;
        #endif
        vWPos = (modelMatrix * wp).xyz; vPaint = paint; }`);
    let f = s.fragmentShader;
    f = must(f, '#include <common>', `#include <common>\nvarying vec4 vPaint; varying float vVar; uniform vec3 uTrans;\n${LIGHT_PARS}
float leafHash(vec2 p) { vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }`);
    f = must(f, '#include <map_fragment>', /* glsl */ `
      vec4 leaf = texture2D(map, vMapUv);
      vec2 tsz = vec2(textureSize(map, 0)), tdx = dFdx(vMapUv) * tsz, tdy = dFdy(vMapUv) * tsz;
      float leafLod = max(0.0, 0.5 * log2(max(1e-8, max(dot(tdx, tdx), dot(tdy, tdy)))));
      #ifdef CROWN
        // Вдали mip-уровни усредняют листья в ровное пятно, и карточка слипается в лоскут. Возвращаем ей листья: клетки
        // привязаны к рисунку, а их размер идёт за расстоянием и не бывает меньше пары пикселей, поэтому крона не мерцает.
        float far = smoothstep(1.3, 3.2, leafLod), oct = max(3.2, leafLod + 1.0), o0 = floor(oct), oF = oct - o0;
        vec2 lt = mat2(0.819, 0.574, -0.574, 0.819) * vMapUv * tsz + vPaint.ga * 517.0;
        vec2 c0 = floor(lt * exp2(-o0)), c1 = floor(lt * exp2(-o0 - 1.0));
        float fleck = (mix(leafHash(c0), leafHash(c1 + 71.0), oF) - 0.5) / sqrt(oF * oF + (1.0 - oF) * (1.0 - oF)) + 0.5;
        float shine = (mix(leafHash(c0 + 19.0), leafHash(c1 + 43.0), oF) - 0.5) / sqrt(oF * oF + (1.0 - oF) * (1.0 - oF));
        leaf.a = leaf.a * (1.0 + 0.05 * min(leafLod, 4.0)) + (0.42 - mix(0.40, 0.12 + 0.66 * fleck, far));
        leaf.rgb *= 1.0 + shine * far * 1.05;
        // Карточка, повёрнутая к нам ребром, сжимает листья в штрихи: такие плавно убираем, их место закрывают соседние.
        float edgeOn = abs(dot(normalize(cross(dFdx(vViewPosition), dFdy(vViewPosition))), normalize(vViewPosition)));
        leaf.a *= smoothstep(0.04, 0.36, edgeOn);
      #else
        leaf.a *= 1.0 + min(leafLod, 6.0) * 0.16;
      #endif
      vec3 hue = mix(vec3(0.86, 0.95, 0.90), vec3(1.16, 1.05, 0.84), vPaint.a * 0.6 + vVar * 0.4);
      diffuseColor.rgb *= leaf.rgb * hue; diffuseColor.a *= leaf.a;
      float surfaceAO = vPaint.r; float surfaceSunOcclusion = mix(0.62, 1.0, vPaint.r); float specularOpen = 0.0;
      surfaceGloss = 0.42; // лист видит небо сквозь соседние листья: с полным отражением зелень в тени подёргивается сизой пеленой
      vec3 leafTransmission = leaf.rgb * uTrans * 1.75 * mix(0.6, 1.0, vPaint.r);`);
    // Порог центрируем по градиенту альфы: штатный вариант three.js съедает кончики травинок, и они рвутся на точки.
    f = must(f, '#include <alphatest_fragment>', `
      #ifdef ALPHA_TO_COVERAGE
        diffuseColor.a = clamp((diffuseColor.a - alphaTest) / max(fwidth(diffuseColor.a), 1e-4) + 0.5, 0.0, 1.0);
        if (diffuseColor.a <= 0.0) discard;
      #else
        if (diffuseColor.a < alphaTest) discard;
      #endif`);
    // Нормаль листа указывает, откуда к нему приходит свет, а не куда повёрнута карточка: у обеих сторон она одна.
    f = must(f, '#include <normal_fragment_begin>', must(ShaderChunk.normal_fragment_begin, 'gl_FrontFacing ? 1.0 : - 1.0', '1.0'));
    s.fragmentShader = patchLighting(f, (n) => ShaderChunk[n as keyof typeof ShaderChunk]);
  };
  mat.customProgramCacheKey = () => `foliage:${spec.kind}:${!!spec.normal}:${sh.sunTaps}:${spec.cells ?? 0}`;

  const depth = new MeshDepthMaterial({ depthPacking: RGBADepthPacking, map: spec.color, alphaTest: (spec.alphaTest ?? 0.42) * 0.9, side: DoubleSide });
  depth.onBeforeCompile = (s: WebGLProgramParametersWithUniforms) => {
    Object.assign(s.uniforms, wind);
    s.vertexShader = must(s.vertexShader, '#include <common>', `#include <common>\n${WIND}`);
    s.vertexShader = must(s.vertexShader, '#include <begin_vertex>', APPLY(grass));
  };
  depth.customProgramCacheKey = () => `foliage-depth:${grass}`;
  return { main: mat, depth, fade };
}
