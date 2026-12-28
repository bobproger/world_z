import {
  Color, DoubleSide, FrontSide, MeshPhysicalMaterial, MeshStandardMaterial, ShaderChunk, Vector4,
  type IUniform, type Texture, type WebGLProgramParametersWithUniforms,
} from 'three';
import { LIGHT_PARS, must, patchLighting, type LightUniforms } from './lighting';

export interface ScanSet { color: Texture; nrh: Texture; size: number } // size — реальная ширина скана, м
export type LightMode = 'ground' | 'wall' | 'probe';

export interface SurfaceSpec {
  name: string;
  light: LightMode;
  a: ScanSet;
  b?: ScanSet;
  c?: ScanSet;
  blend?: 'wall' | 'ground' | 'vertex';
  mask?: Texture;              // стены: R облупленность, G грязь, B сырость, A швы и трещины
  tint?: number;
  gain?: number;               // скан нормирован к серому, цвет приходит из вершины
  tintB?: number;
  rough?: [number, number];    // сдвиг и множитель шероховатости
  metal?: number;
  normal?: number;
  wet?: number;                // постоянная влажность поверхности
  puddles?: boolean;
  parallax?: boolean;
  detail?: boolean;
  antiTile?: boolean;
  clearcoat?: number;
  env?: Texture | null;
  envIntensity?: number;
  specularOpen?: number;
  vertexTint?: boolean;
  doubleSide?: boolean;
  triplanar?: boolean;
  atlas?: boolean;             // своя развёртка: альфа цвета — металл, альфа рельефа — затенение
}

export interface SurfaceShared { light: LightUniforms; extra: Record<string, IUniform>; sunTaps: number; parallax: boolean; detail: boolean; reflect: boolean }

const VERT_PARS = /* glsl */ `
varying vec3 vWPos;
varying vec3 vWNormal;
varying vec2 vMUv;
varying vec4 vPaint;
varying vec3 vTint;
#ifdef LIT_WALL
attribute vec2 uv1;
varying vec2 vWallUv;
#endif
`;
const VERT_MAIN = /* glsl */ `
#include <project_vertex>
{
  vec4 wp = vec4( transformed, 1.0 );
  vec3 wn = objectNormal;
  #ifdef USE_INSTANCING
    wp = instanceMatrix * wp;
    wn = mat3( instanceMatrix ) * wn;
  #endif
  vWPos = ( modelMatrix * wp ).xyz;
  vWNormal = normalize( mat3( modelMatrix ) * wn );
  vMUv = uv;
  vPaint = paint;
  vTint = tint.rgb * tint.rgb; // в вершине хранится корень из линейного альбедо
  #ifdef LIT_WALL
    vWallUv = uv1;
  #endif
}
`;

const FRAG_PARS = /* glsl */ `
varying vec3 vWNormal;
varying vec2 vMUv;
varying vec3 vTint;
varying vec4 vPaint; // R затенение, G грязь, B сырость, A индивидуальная вариация
uniform sampler2D aColor; uniform sampler2D aNrh; uniform float aSize;
#ifdef LAYER_B
uniform sampler2D bColor; uniform sampler2D bNrh; uniform float bSize; uniform vec3 uTintB;
#endif
#ifdef LAYER_C
uniform sampler2D cColor; uniform sampler2D cNrh; uniform float cSize;
#endif
uniform vec3 uTint; uniform vec4 uRough; uniform vec3 uCam;
#ifdef BLEND_WALL
uniform sampler2D uMask;
#endif
#ifdef BLEND_GROUND
uniform sampler2D uGroundMask; // R старая заплатка, G грязь и песок, B глубина воды, A расстояние до трещины
#endif
#ifdef PLANAR_REFLECT
uniform sampler2D uReflect; uniform mat4 uReflectMatrix; uniform float uReflectLod; uniform float uReflectOn;
#endif

float hash12(vec2 p) { vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float vnoise(vec2 p) {
  vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
  return mix(mix(hash12(i), hash12(i + vec2(1,0)), f.x), mix(hash12(i + vec2(0,1)), hash12(i + vec2(1,1)), f.x), f.y);
}
struct Scan { vec3 color; vec3 n; float rough; float h; };
vec2 rot(vec2 p) { return vec2(p.x * 0.8290 - p.y * 0.5592, p.x * 0.5592 + p.y * 0.8290); }
vec2 unrot(vec2 p) { return vec2(p.x * 0.8290 + p.y * 0.5592, -p.x * 0.5592 + p.y * 0.8290); }

Scan readScan(sampler2D tc, sampler2D tn, vec2 uv) {
  vec4 d = texture2D(tn, uv);
  Scan s; s.color = texture2D(tc, uv).rgb; s.n = vec3(d.xy * 2.0 - 1.0, 0.0); s.rough = d.z; s.h = d.w;
  return s;
}
// Второй отсчёт повёрнут и сдвинут: повтор плитки перестаёт читаться, а резкость сохраняется.
Scan readScanFree(sampler2D tc, sampler2D tn, vec2 uv, float w) {
  Scan s = readScan(tc, tn, uv);
  #ifdef ANTI_TILE
    Scan t = readScan(tc, tn, rot(uv) * 0.93 + vec2(0.37, 0.71));
    t.n.xy = unrot(t.n.xy);
    float k = smoothstep(0.38, 0.62, w + (t.h - s.h) * 0.35);
    s.color = mix(s.color, t.color, k); s.n = mix(s.n, t.n, k); s.rough = mix(s.rough, t.rough, k); s.h = mix(s.h, t.h, k);
  #endif
  return s;
}
void mixScan(inout Scan s, Scan t, float k) { s.color = mix(s.color, t.color, k); s.n = mix(s.n, t.n, k); s.rough = mix(s.rough, t.rough, k); s.h = mix(s.h, t.h, k); }
mat3 tangentFrame(vec3 p, vec3 n, vec2 uv) {
  vec3 q0 = dFdx(p), q1 = dFdy(p); vec2 s0 = dFdx(uv), s1 = dFdy(uv);
  vec3 q1p = cross(q1, n), q0p = cross(n, q0);
  vec3 T = q1p * s0.x + q0p * s1.x, B = q1p * s0.y + q0p * s1.y;
  float d = max(dot(T, T), dot(B, B));
  float k = d == 0.0 ? 0.0 : inversesqrt(d);
  return mat3(T * k, B * k, n);
}
`;

const FRAG_SURFACE = /* glsl */ `
  vec2 muv = vMUv;
  float camDist = distance(vWPos, uCam);
  vec3 gN = normalize(vWNormal + vec3(1e-5, 2e-5, 0.0)) * (gl_FrontFacing ? 1.0 : -1.0);
  float surfaceSunOcclusion = 1.0;
  float wetK = uRough.w + vPaint.b * 0.8;
  float dirtK = vPaint.g;
  float waterK = 0.0;
  #ifdef PARALLAX
    // Рельеф вблизи: 12 шагов луча по высоте скана, глубина ограничена, под острым углом гаснет.
    if (camDist < 5.0) {
      mat3 TB = tangentFrame(vWPos, gN, muv);
      vec3 V = normalize(uCam - vWPos);
      vec3 vt = vec3(dot(V, TB[0]), dot(V, TB[1]), dot(V, gN));
      float depth = PARALLAX_DEPTH * smoothstep(5.0, 2.5, camDist) * smoothstep(0.08, 0.35, vt.z);
      vec2 dir = vt.xy / max(vt.z, 0.25) * depth;
      vec2 gx = dFdx(muv / aSize), gy = dFdy(muv / aSize);
      float layer = 0.0, prevH = 0.0; float h = 1.0 - textureGrad(aNrh, muv / aSize, gx, gy).a;
      vec2 off = vec2(0.0);
      for (int i = 0; i < 12; i++) {
        if (layer >= h) break;
        prevH = h - layer; layer += 1.0 / 12.0; off = -dir * layer;
        h = 1.0 - textureGrad(aNrh, (muv + off) / aSize, gx, gy).a;
      }
      float after = h - layer, w = after / (after - prevH + 1e-4);
      muv += off + dir * (1.0 / 12.0) * clamp(w, 0.0, 1.0);
    }
  #endif
  float macro = vnoise(muv * 0.23 + 3.7) * 0.6 + vnoise(muv * 0.071) * 0.4;
  Scan s = readScanFree(aColor, aNrh, muv / aSize, vnoise(muv * 0.55));
  s.color *= uTint * vTint;

  #ifdef BLEND_WALL
  {
    vec4 m = texture2D(uMask, vWallUv);
    // Край облупленной краски ломается по высоте скана, поэтому граница резкая и неровная.
    float edge = m.r + (0.5 - s.h) * 0.13 + (vnoise(muv * 9.0) - 0.5) * 0.12 + (vnoise(muv * 34.0) - 0.5) * 0.05;
    float peel = smoothstep(0.47, 0.53, edge);
    #ifdef LAYER_B
      Scan u = readScan(bColor, bNrh, muv / bSize); u.color *= uTintB;
      #ifdef LAYER_C
        float deep = smoothstep(0.74, 0.79, edge);
        mixScan(u, readScan(cColor, cNrh, muv / cSize), deep);
      #endif
      // Толщина слоя краски: светлая кромка и тень с нижней стороны скола.
      vec2 g = vec2(dFdx(edge), dFdy(edge));
      float rim = smoothstep(0.40, 0.47, edge) * (1.0 - smoothstep(0.50, 0.60, edge));
      mixScan(s, u, peel);
      s.color *= 1.0 - rim * 0.30;
      s.n.xy += clamp(-g * 6.0, -0.7, 0.7) * rim;
    #endif
    float crack = 1.0 - smoothstep(0.03, 0.11, m.a + (vnoise(muv * 60.0) - 0.5) * 0.05);
    s.color *= 1.0 - crack * 0.62; s.h -= crack * 0.5;
    dirtK += m.g * 0.9; wetK += m.b * 0.8;
  }
  #endif

  #ifdef BLEND_GROUND
  {
    vec4 m = texture2D(uGroundMask, (vWPos.xz - uGroundRect.xy) * uGroundRect.zw);
    float brk = vnoise(vWPos.xz * 21.0) * 0.6 + vnoise(vWPos.xz * 67.0) * 0.4;
    #ifdef LAYER_B
      float k = smoothstep(0.46, 0.54, m.r + (brk - 0.5) * 0.10);
      mixScan(s, readScanFree(bColor, bNrh, vWPos.xz / bSize, vnoise(vWPos.zx * 0.6)), k);
      float seam = 1.0 - smoothstep(0.0, 0.10, abs(m.r + (brk - 0.5) * 0.10 - 0.5));
      s.color *= 1.0 - seam * 0.28;
    #endif
    // Трещина: поле расстояний ломается крошкой, внутри видны стенка и тёмное дно.
    float cd = m.a + (brk - 0.5) * 0.05 + (0.5 - s.h) * 0.05 + (vnoise(vWPos.xz * 1.9 + 11.0) - 0.42) * 0.11;
    float crack = 1.0 - smoothstep(0.045, 0.135, cd);
    vec2 cg = vec2(dFdx(m.a), dFdy(m.a));
    s.color *= mix(vec3(1.0), vec3(0.36, 0.34, 0.31) + 0.16 * brk, crack);
    s.n.xy += clamp(cg * 9.0, -0.8, 0.8) * (1.0 - smoothstep(0.05, 0.22, cd));
    s.h -= crack * 0.8; s.rough = mix(s.rough, 0.95, crack);
    surfaceSunOcclusion *= 1.0 - crack * 0.55;
    #ifdef LAYER_C
      // Песок оседает в углублениях и вдоль бордюров.
      float sand = smoothstep(0.50, 0.64, m.g + (0.5 - s.h) * 0.45 + (brk - 0.5) * 0.18);
      mixScan(s, readScan(cColor, cNrh, vWPos.xz / cSize), sand * 0.92);
    #endif
    dirtK += m.g * 0.25;
    // Вода заполняет низины: уровень сравнивается с высотой зёрен, поэтому кромка рваная.
    float level = m.b * 1.9 - 0.62;
    float depth = level - (s.h - 0.5) * 0.42 - (brk - 0.5) * 0.05;
    wetK += smoothstep(-0.62, 0.02, level + (macro - 0.5) * 0.3);
    // После дождя асфальт сохнет пятнами: в мелких просадках и под деревьями влага держится дольше.
    float damp = vnoise(vWPos.xz * 0.31 + 5.1) * 0.6 + vnoise(vWPos.xz * 1.13) * 0.28 + vnoise(vWPos.xz * 4.7) * 0.12;
    wetK += smoothstep(0.50, 0.66, damp + (0.5 - s.h) * 0.10) * 0.42;
    #ifdef PUDDLES
      waterK = smoothstep(0.0, 0.10, depth);
      float film = smoothstep(0.0, 0.55, depth);
      s.color *= mix(vec3(1.0), vec3(0.30, 0.305, 0.295), film);
    #endif
  }
  #endif

  // Пыль и грязь — вариация цвета с причиной (углы, подтёки, бордюры), а не случайный шум.
  dirtK = clamp(dirtK * (0.72 + 0.56 * vnoise(muv * 3.1)), 0.0, 1.0);
  s.color = mix(s.color, s.color * vec3(0.46, 0.41, 0.35) + vec3(0.012, 0.010, 0.007), dirtK);
  s.color *= 0.88 + 0.24 * macro;
  #ifdef VERTEX_TINT
    s.color *= 0.78 + 0.44 * vPaint.a;
  #endif
  s.rough = mix(s.rough, 0.93, dirtK * 0.6);

  #ifdef DETAIL
    if (camDist < 4.0) {
      vec4 d = texture2D(aNrh, rot(muv) / aSize * 6.7);
      float dk = smoothstep(4.0, 1.2, camDist);
      s.n.xy += unrot(d.xy * 2.0 - 1.0) * 0.55 * dk;
      s.color *= 1.0 + (d.a - 0.5) * 0.34 * dk;
      s.rough = clamp(s.rough + (d.z - 0.5) * 0.16 * dk, 0.03, 1.0);
    }
  #endif

  wetK = clamp(wetK, 0.0, 1.0);
  // Грязная поверхность уже тёмная: влага почти не затемняет её дальше, иначе сырой цоколь в тени становится чёрной дырой.
  s.color *= mix(1.0, 0.50, wetK * smoothstep(0.25, 0.8, s.rough) * (1.0 - 0.75 * dirtK));
  s.rough = mix(s.rough, max(0.32, s.rough * 0.50), wetK);
  vec2 ripple = vec2(0.0);
  #ifdef PUDDLES
    if (waterK > 0.0) {
      vec2 rp = vWPos.xz * 7.0;
      ripple = (vec2(vnoise(rp + uTime * vec2(0.9, 0.35)), vnoise(rp.yx + uTime * vec2(-0.5, 0.8))) - 0.5) * 0.020;
      s.n.xy = mix(s.n.xy, ripple, waterK);
      s.rough = mix(s.rough, 0.025, waterK);
    }
  #endif
  #ifdef ATLAS
    float surfaceAO = vPaint.r * s.h;
    surfaceSunOcclusion = 1.0;
    float atlasMetal = texture2D(aColor, muv / aSize).a;
  #else
  float surfaceAO = vPaint.r * mix(0.62 + 0.38 * smoothstep(0.0, 0.6, s.h), 1.0, waterK);
  surfaceSunOcclusion *= mix(0.74 + 0.26 * smoothstep(0.05, 0.5, s.h), 1.0, waterK);
  #endif
  float specularOpen = uRough.z;
  diffuseColor.rgb = s.color;
  vec3 leafTransmission = vec3(0.0);
`;

const FRAG_NORMAL = /* glsl */ `
#include <normal_fragment_begin>
{
  mat3 TB = tangentFrame(vWPos, gN, vMUv);
  vec2 nxy = s.n.xy * uRough.x;
  vec3 wn = normalize(TB[0] * nxy.x + TB[1] * nxy.y + gN * sqrt(max(0.04, 1.0 - dot(nxy, nxy))));
  normal = normalize((viewMatrix * vec4(wn, 0.0)).xyz);
}
`;

const FRAG_REFLECT = /* glsl */ `
#ifdef PLANAR_REFLECT
  if (wetK > 0.02 && uReflectOn > 0.0) {
    // Плоское отражение: чёткое в луже, размытое по mip-уровням на мокрой крошке.
    vec4 rc = uReflectMatrix * vec4(vWPos, 1.0);
    vec2 ruv = rc.xy / rc.w + (s.n.xy * mix(0.05, 1.0, waterK)) * mix(0.35, 1.6, waterK);
    vec3 refl = textureLod(uReflect, ruv, (1.0 - waterK) * uReflectLod).rgb;
    float keep = max(waterK, wetK * 0.55) * uReflectOn;
    radiance = mix(radiance, refl, keep);
  }
#endif
`;

/** Собирает физически корректный материал поверх стандартного шейдера three.js. */
export function createSurface(spec: SurfaceSpec, sh: SurfaceShared): MeshStandardMaterial {
  const physical = (spec.clearcoat ?? 0) > 0;
  const mat = physical
    ? new MeshPhysicalMaterial({ clearcoat: spec.clearcoat, clearcoatRoughness: 0.06 })
    : new MeshStandardMaterial();
  mat.name = spec.name;
  mat.metalness = spec.metal ?? 0;
  mat.roughness = 1;
  mat.side = spec.doubleSide ? DoubleSide : FrontSide;
  if (spec.env) mat.envMap = spec.env;
  mat.envMapIntensity = spec.envIntensity ?? 1;

  const planar = !!spec.puddles && sh.reflect;
  const defs: Record<string, string | number> = {
    [spec.light === 'ground' ? 'LIT_GROUND' : spec.light === 'wall' ? 'LIT_WALL' : 'LIT_PROBE']: 1,
    SUN_TAPS: sh.sunTaps,
  };
  if (spec.b) defs['LAYER_B'] = 1;
  if (spec.c) defs['LAYER_C'] = 1;
  if (spec.blend === 'wall') defs['BLEND_WALL'] = 1;
  if (spec.blend === 'ground') defs['BLEND_GROUND'] = 1;
  if (spec.antiTile) defs['ANTI_TILE'] = 1;
  if (spec.puddles) defs['PUDDLES'] = 1;
  if (planar) defs['PLANAR_REFLECT'] = 1;
  if (spec.atlas) defs['ATLAS'] = 1;
  if (spec.vertexTint) defs['VERTEX_TINT'] = 1;
  if (spec.detail !== false && sh.detail) defs['DETAIL'] = 1;
  if (spec.parallax && sh.parallax) { defs['PARALLAX'] = 1; defs['PARALLAX_DEPTH'] = '0.018'; }
  mat.defines = { ...mat.defines, ...defs };

  const [ro, rm] = spec.rough ?? [0, 1];
  const uniforms: Record<string, IUniform> = {
    aColor: { value: spec.a.color }, aNrh: { value: spec.a.nrh }, aSize: { value: spec.a.size },
    uTint: { value: new Color(spec.tint ?? 0xffffff).multiplyScalar(spec.gain ?? 1) }, uTintB: { value: new Color(spec.tintB ?? 0xffffff) },
    uRough: { value: new Vector4(spec.normal ?? 1, 0, spec.specularOpen ?? 0, spec.wet ?? 0) },
  };
  if (spec.b) Object.assign(uniforms, { bColor: { value: spec.b.color }, bNrh: { value: spec.b.nrh }, bSize: { value: spec.b.size } });
  if (spec.c) Object.assign(uniforms, { cColor: { value: spec.c.color }, cNrh: { value: spec.c.nrh }, cSize: { value: spec.c.size } });
  if (spec.mask) uniforms['uMask'] = { value: spec.mask };

  mat.onBeforeCompile = (shader: WebGLProgramParametersWithUniforms) => {
    Object.assign(shader.uniforms, sh.light, sh.extra, uniforms);
    shader.vertexShader = must(shader.vertexShader, '#include <common>', `#include <common>\nattribute vec4 paint;\nattribute vec4 tint;\n${VERT_PARS}`);
    shader.vertexShader = must(shader.vertexShader, '#include <project_vertex>', VERT_MAIN);
    let f = shader.fragmentShader;
    f = must(f, '#include <common>', `#include <common>\n#include <packing>\n${LIGHT_PARS}\n${FRAG_PARS}`);
    f = must(f, '#include <map_fragment>', FRAG_SURFACE);
    f = must(f, '#include <roughnessmap_fragment>', `float roughnessFactor = clamp(s.rough * ${rm.toFixed(3)} + ${ro.toFixed(3)}, 0.02, 1.0);`);
    if (spec.atlas) f = must(f, '#include <metalnessmap_fragment>', 'float metalnessFactor = atlasMetal;');
    f = must(f, '#include <normal_fragment_begin>', FRAG_NORMAL);
    f = patchLighting(f, (n) => ShaderChunk[n as keyof typeof ShaderChunk]);
    f = must(f, '#include <lights_fragment_end>', `${FRAG_REFLECT}\n#include <lights_fragment_end>`);
    shader.fragmentShader = f;
  };
  mat.customProgramCacheKey = () => `surface:${Object.entries(defs).map(([k, v]) => k + v).join()}:${ro}:${rm}`;
  return mat;
}
