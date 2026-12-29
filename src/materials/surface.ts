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
  d?: ScanSet;
  blend?: 'wall' | 'ground' | 'soil' | 'moss' | 'rust';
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
  depth?: number;         // глубина рельефа для параллакса, м
  detail?: boolean;
  antiTile?: boolean;
  clearcoat?: number;
  env?: Texture | null;
  envIntensity?: number;
  specularOpen?: number;
  vertexTint?: boolean;
  indoor?: boolean;            // комнаты за открытыми окнами: запечённого света внутри стен нет
  lip?: boolean;          // тонкая кромка трещины: край обрезается по зёрнам скана
  wire?: boolean;              // провода: вдали не тоньше пикселя, иначе они рассыпаются в пунктир
  doubleSide?: boolean;
  triplanar?: boolean;
  atlas?: boolean;             // своя развёртка: альфа цвета — металл, альфа рельефа — затенение
}

export interface SurfaceShared { light: LightUniforms; extra: Record<string, IUniform>; sunTaps: number; parallax: boolean; detail: boolean; reflect: boolean }

const VERT_PARS = /* glsl */ `
varying vec3 vWPos;
varying vec3 vWNormal;
#ifdef BLEND_SOIL
uniform vec4 uSoilSink;
#endif
#if defined(BLEND_RUST) || defined(BLEND_WALL) || defined(INDOOR)
varying float vBase; // что под краской: 1 — сталь, 0.5 — дерево, 0 — пластик; у стен 0 — дно скола
#endif
varying vec2 vMUv;
varying vec4 vPaint;
varying vec3 vTint;
#ifdef WIRE
uniform vec2 uRes;
#endif
#ifdef LIT_WALL
attribute vec2 uv1;
varying vec2 vWallUv;
#endif
`;
const VERT_MAIN = /* glsl */ `
#ifdef BLEND_SOIL
  transformed.y -= uSoilSink.w * uSoilSink.z * tint.a * (1.0 - smoothstep(1.45, 2.05, distance((modelMatrix * vec4(transformed, 1.0)).xz, uSoilSink.xy)));
#endif
#ifdef WIRE
{
  vec4 vp = modelViewMatrix * vec4(transformed, 1.0);
  float halfPx = -vp.z / (projectionMatrix[1][1] * uRes.y);
  transformed += objectNormal * max(0.0, halfPx * 1.15 - 0.007);
}
#endif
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
  #ifdef USE_INSTANCING
    vPaint.a = fract( vPaint.a + instanceMatrix[3].x * 3.17 + instanceMatrix[3].z * 5.71 ); // двух одинаковых предметов рядом не бывает
  #endif
  #if defined(BLEND_RUST) || defined(BLEND_WALL) || defined(INDOOR)
    vBase = tint.a;
  #endif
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
#if defined(BLEND_RUST) || defined(BLEND_WALL) || defined(INDOOR)
varying float vBase;
#endif
varying vec4 vPaint; // R затенение, G грязь, B сырость, A индивидуальная вариация
uniform sampler2D aColor; uniform sampler2D aNrh; uniform float aSize;
#ifdef LAYER_B
uniform sampler2D bColor; uniform sampler2D bNrh; uniform float bSize; uniform vec3 uTintB;
#endif
#ifdef LAYER_C
uniform sampler2D cColor; uniform sampler2D cNrh; uniform float cSize;
#endif
#ifdef LAYER_D
uniform sampler2D dColor; uniform sampler2D dNrh; uniform float dSize;
#endif
uniform vec3 uTint; uniform vec4 uRough; uniform vec3 uCam;
#ifdef BLEND_WALL
uniform sampler2D uMask;
#endif
#if defined(BLEND_GROUND) || defined(BLEND_SOIL)
// Асфальт: R старая заплатка, G грязь и песок, B глубина воды, A расстояние до трещины.
// Газон:   R дёрн, G прелая листва, B сырость, A натоптано.
uniform sampler2D uGroundMask;
// Общая: R следы шин и масло, G мох в стыках, B затенение у опор, стволов и под машинами.
uniform sampler2D uDetailMask;
uniform float uGrassEnd;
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
  float surfaceSunOcclusion = mix(0.30, 1.0, smoothstep(0.12, 0.62, vPaint.r)); // в щелях и под кромками прямого солнца почти нет
  float wetK = uRough.w + vPaint.b * 0.8;
  float dirtK = vPaint.g;
  float waterK = 0.0;
  float contact = 1.0;
  #ifdef PARALLAX
    // Рельеф вблизи: 12 шагов луча по высоте скана, глубина ограничена, под острым углом гаснет.
    if (camDist < 5.0 && vPaint.r > 0.80) { // стенкам щелей параллакс не нужен: там настоящая геометрия
      mat3 TB = tangentFrame(vWPos, gN, muv);
      vec3 V = normalize(uCam - vWPos);
      vec3 vt = vec3(dot(V, TB[0]), dot(V, TB[1]), dot(V, gN));
      float depth = PARALLAX_DEPTH * smoothstep(5.0, 2.5, camDist) * smoothstep(0.80, 0.97, vPaint.r) * smoothstep(0.08, 0.35, vt.z);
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
  float grainH = s.h;

  #ifdef BLEND_WALL
  {
    vec4 m = texture2D(uMask, vWallUv);
    // Край облупленной краски ломается по высоте скана, поэтому граница резкая и неровная.
    float edge = m.r + (0.5 - s.h) * 0.13 + (vnoise(muv * 9.0) - 0.5) * 0.12 + (vnoise(muv * 34.0) - 0.5) * 0.05;
    if (vBase < 0.5) edge = 1.0; // в сколе видна не краска, а щебень бетона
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

  #ifdef BLEND_RUST
  if (vBase > 0.25 && camDist < 40.0) {
    // Краска облезает хлопьями: под ней ржавое железо или серое дерево. Сильнее внизу, у стыков и там, где стоит вода.
    vec2 pq = muv + vPaint.a * 53.0;
    float e = vnoise(pq * 5.3) * 0.40 + vnoise(pq * 17.0) * 0.30 + vnoise(pq * 59.0) * 0.20 + vnoise(pq * 170.0) * 0.10;
    float th = 0.81 - 0.27 * clamp(vPaint.g * 0.9 + vPaint.b * 0.5 + (1.0 - vPaint.r) * 0.5 + (vPaint.a - 0.5) * 0.22, 0.0, 1.0);
    float bare = smoothstep(th, th + 0.022, e), lip = smoothstep(th - 0.030, th, e) * (1.0 - bare), halo = smoothstep(th - 0.16, th, e);
    #ifdef LAYER_B
      Scan ru = readScan(bColor, bNrh, muv / bSize);
      ru.color = vBase > 0.75 ? ru.color * vec3(0.66, 0.80, 0.78) : vec3(0.21, 0.185, 0.15) * (0.55 + 0.9 * vnoise(muv * vec2(210.0, 9.0)));
      s.color *= mix(vec3(1.0), vBase > 0.75 ? vec3(0.76, 0.66, 0.54) : vec3(0.80), halo * 0.55) * (1.0 + 0.10 * lip);
      vec2 eg = vec2(dFdx(e), dFdy(e));
      s.n.xy -= clamp(eg * 7.0, -0.5, 0.5) * lip;
      mixScan(s, ru, bare);
      s.rough = mix(s.rough, 0.88, bare);
    #endif
  }
  #endif

  #ifdef BLEND_MOSS
  {
    // Мох держится у земли, на теневой стороне и в углублениях; граница идёт по рельефу скана.
    vec3 wN = normalize(vWNormal);
    float north = smoothstep(-0.3, 0.9, dot(wN.xz, vec2(-0.67, -0.74))) * 0.55 + max(0.0, wN.y) * 0.45;
    float mk = vPaint.b * (0.62 + 0.70 * north) + (vnoise(vWPos.xz * 3.1 + vWPos.y * vec2(4.0, 2.7)) - 0.5) * 0.85 + (0.5 - s.h) * 0.45;
    float k = smoothstep(0.50, 0.72, mk) * step(0.02, vPaint.b);
    #ifdef BARK
      surfaceGloss = 0.45; // ветка внутри куста видит листья, а не открытое небо: с полным отражением кора отливает сталью
    #endif
    #ifdef LAYER_B
      Scan mo = readScan(bColor, bNrh, muv / bSize); mo.color *= uTintB * (0.72 + 0.6 * vnoise(vWPos.xz * 11.0 + vWPos.y * 9.0));
      mixScan(s, mo, k);
    #endif
  }
  #endif

  #ifdef BLEND_SOIL
  {
    vec4 m = texture2D(uGroundMask, (vWPos.xz - uGroundRect.xy) * uGroundRect.zw);
    float brk = vnoise(vWPos.xz * 7.0) * 0.45 + vnoise(vWPos.xz * 23.0) * 0.35 + vnoise(vWPos.xz * 71.0) * 0.20;
    // Натоптанная земля глаже, светлее и суше; дёрн держится на буграх, прелая листва — в ямках.
    s.n.xy *= 1.0 - 0.55 * m.a; s.color *= 0.90 + 0.22 * m.a; // после дождя голая земля тёмная: тропинка светлее лишь настолько, насколько успела обсохнуть
    // Плетение травинок: тёмные просветы и светлые стебли, вытянутые вразнобой.
    vec2 bp = vWPos.xz + (vec2(vnoise(vWPos.xz * 9.0), vnoise(vWPos.zx * 9.0 + 3.0)) - 0.5) * 0.09;
    float blade = vnoise(vec2(bp.x + bp.y, bp.x - bp.y) * vec2(21.0, 88.0)) * 0.5 + vnoise(bp.yx * vec2(27.0, 104.0) + 7.0) * 0.5;
    // Дальше рисунок мельче пикселя и рябил бы, а ближе полутора метров «травинки» шума крупнее настоящих: там работает сам скан.
    float nearK = smoothstep(11.0, 3.5, camDist) * smoothstep(0.6, 1.9, camDist);
    #ifdef LAYER_B
      float turf = smoothstep(0.42, 0.60, m.r + (brk - 0.5) * 0.62 + (s.h - 0.5) * 0.22);
      Scan tf = readScanFree(bColor, bNrh, vWPos.xz / bSize, vnoise(vWPos.zx * 0.7));
      tf.color *= uTintB * mix(vec3(1.10, 1.0, 0.80), vec3(0.80, 1.0, 0.92), vnoise(vWPos.xz * 0.37 + 4.0));
      float bladeK = smoothstep(0.30, 0.68, blade);
      tf.color *= mix(1.0, 0.54 + 0.92 * bladeK, 0.85 * nearK); tf.n.xy += (vec2(blade, vnoise(bp * 71.0)) - 0.5) * 0.9 * nearK;
      mixScan(s, tf, turf);
    #endif
    #ifdef LAYER_C
      float leafK = smoothstep(0.46, 0.62, m.g + (brk - 0.5) * 0.60 + (0.5 - s.h) * 0.25);
      mixScan(s, readScan(cColor, cNrh, rot(vWPos.xz) / cSize), leafK * 0.96);
    #endif
    // Дальше последних травинок газон остаётся травой: тот же средний цвет и рябь пучков вместо голой земли.
    float lawn = smoothstep(0.30, 0.62, m.r + (brk - 0.5) * 0.35) * smoothstep(uGrassEnd * 0.26, uGrassEnd * 0.62, camDist);
    float tuft = vnoise(vWPos.xz * vec2(9.0, 9.7)) * 0.5 + vnoise(vWPos.xz * 3.1 + 5.0) * 0.5;
    float patchy = vnoise(vWPos.xz * 0.31 + 2.0) * 0.55 + vnoise(vWPos.xz * 1.15) * 0.45; // куртины: где гуще и темнее, где подсохло
    tuft = clamp(tuft * 0.75 + (patchy - 0.5) * 1.1 + 0.10, 0.0, 1.0);
    // Между пучками видны тени и стебли: высота скана даёт зерно, а вдали она сама усредняется к единице.
    float weave = clamp(0.30 + 1.40 * mix(0.5, s.h * 0.55 + blade * 0.45, 0.35 + 0.65 * nearK), 0.25, 1.7);
    weave *= mix(1.0, 0.45 + 1.10 * smoothstep(0.30, 0.68, blade), nearK * 0.8);
    s.color = mix(s.color, mix(vec3(0.028, 0.050, 0.010), vec3(0.084, 0.098, 0.030), tuft) * weave, lawn);
    s.n *= 1.0 - 0.35 * lawn; s.rough = mix(s.rough, 0.92, lawn);
    surfaceGloss = 1.0 - max(max(0.92 * lawn, 0.75 * smoothstep(0.30, 0.55, m.r)), 0.50);
    #ifdef LAYER_C
      surfaceGloss *= 1.0 - 0.7 * leafK; // прелая листва матовая: блик на каждом листочке рябил бы солью с перцем
    #endif
    wetK += m.b * (0.75 + 0.5 * brk) * (1.0 - lawn);
    contact = texture2D(uDetailMask, (vWPos.xz - uGroundRect.xy) * uGroundRect.zw).b;
  }
  #endif

  #ifdef BLEND_GROUND
  {
    // Маска крупнее зерна: вблизи её координаты сдвигает шум, иначе мелкие трещины выглядят ровными мазками.
    vec2 mw = camDist < 9.0 ? (vec2(vnoise(vWPos.xz * 37.0), vnoise(vWPos.zx * 37.0 + 17.0)) - 0.5) * 0.020 * smoothstep(9.0, 4.0, camDist) : vec2(0.0);
    vec4 m = texture2D(uGroundMask, (vWPos.xz + mw - uGroundRect.xy) * uGroundRect.zw);
    float brk = vnoise(vMUv * 21.0) * 0.6 + vnoise(vMUv * 67.0) * 0.4; // по развёртке: на отвесной стенке трещины мировые XZ тянулись бы полосами
    #ifdef LAYER_D
      // Износ: где выкрошилось вяжущее, проступает старый растрескавшийся слой; переход идёт по зерну.
      float wear = vnoise(vWPos.xz * 0.19 + 9.0) * 0.52 + vnoise(vWPos.xz * 0.63) * 0.30 + vnoise(vWPos.xz * 2.3) * 0.18;
      float dk = smoothstep(0.47, 0.60, wear + (0.5 - s.h) * 0.16 + (1.0 - smoothstep(0.0, 0.5, m.a)) * 0.10);
      mixScan(s, readScan(dColor, dNrh, rot(vMUv) / dSize), dk);
    #endif
    #ifdef LAYER_B
      float k = smoothstep(0.46, 0.54, m.r + (brk - 0.5) * 0.10);
      mixScan(s, readScan(bColor, bNrh, vWPos.xz / bSize), k);
      float seam = 1.0 - smoothstep(0.0, 0.10, abs(m.r + (brk - 0.5) * 0.10 - 0.5));
      s.color *= 1.0 - seam * 0.34;
    #endif
    // Пятна: масло, старая копоть, выгоревшие полосы — тон гуляет на масштабе от ладони до машины.
    float stain = vnoise(vWPos.xz * 0.47 + 21.0) * 0.45 + vnoise(vWPos.xz * 1.7 + 3.0) * 0.33 + vnoise(vWPos.xz * 6.1) * 0.22;
    s.color *= mix(0.70, 1.26, smoothstep(0.24, 0.76, stain));
    // Трещина: поле расстояний ломается крошкой, внутри видны стенка и тёмное дно.
    float cd = m.a + (brk - 0.5) * 0.05 + (0.5 - s.h) * 0.05 + (vnoise(vWPos.xz * 1.9 + 11.0) - 0.50) * 0.09;
    float crack = 1.0 - smoothstep(mix(0.046, 0.030, smoothstep(1.0, 6.0, camDist)), mix(0.072, 0.095, smoothstep(1.0, 6.0, camDist)), cd);
    vec2 cg = vec2(dFdx(m.a), dFdy(m.a));
    s.color *= mix(vec3(1.0), vec3(0.40, 0.36, 0.31) + 0.20 * brk, crack);
    s.n.xy += clamp(cg * 9.0, -0.8, 0.8) * (1.0 - smoothstep(0.05, 0.22, cd));
    s.h -= crack * 0.8; s.rough = mix(s.rough, 0.95, crack);
    surfaceSunOcclusion *= 1.0 - crack * 0.55;
    #ifdef LAYER_C
      // Песок оседает в углублениях и вдоль бордюров.
      float sand = smoothstep(0.50, 0.66, m.g + (0.5 - s.h) * 0.50 + (brk - 0.5) * 0.22);
      mixScan(s, readScan(cColor, cNrh, vWPos.xz / cSize), sand * 0.94);
    #endif
    s.color *= mix(0.34, 1.0, smoothstep(0.12, 0.72, vPaint.r)); // дно щели сырое и забито грязью
    float trench = 1.0 - smoothstep(0.55, 0.90, vPaint.r); s.n.xy *= 1.0 + 0.5 * trench; s.rough = mix(s.rough, 0.98, trench);
    surfaceGloss *= 1.0 - 0.8 * trench;
    s.color *= mix(1.0, 0.55 + 0.95 * smoothstep(0.35, 0.8, vnoise(vMUv * 105.0)), trench); // в изломе видны отдельные камни в вяжущем
    dirtK += m.g * 0.22;
    vec3 dm = texture2D(uDetailMask, (vWPos.xz - uGroundRect.xy) * uGroundRect.zw).rgb;
    contact = dm.b;
    // Накатанная резина ложится на верхушки камней: они темнее и глаже, впадины остаются светлыми.
    float tyre = dm.r * smoothstep(0.25, 0.65, s.h + (brk - 0.5) * 0.35);
    s.color *= 1.0 - 0.46 * tyre; s.rough = mix(s.rough, 0.50, tyre * 0.55);
    // Зелёный налёт и мох в стыках и трещинах, где дольше стоит влага.
    float algae = smoothstep(0.34, 0.80, dm.g * (0.75 + 0.6 * brk) + crack * 0.25 + (0.5 - s.h) * 0.30);
    s.color = mix(s.color, s.color * vec3(0.62, 0.72, 0.38) + vec3(0.006, 0.010, 0.002), algae * 0.75);
    // Вода заполняет низины: уровень сравнивается с высотой зёрен, поэтому кромка рваная.
    float level = m.b * 1.9 - 0.62;
    float depth = level - (s.h - 0.5) * 0.46 - (brk - 0.5) * 0.06;
    wetK += smoothstep(-0.62, 0.02, level + (macro - 0.5) * 0.3);
    // После дождя асфальт сохнет пятнами: в мелких просадках и под деревьями влага держится дольше.
    float damp = vnoise(vWPos.xz * 0.27 + 5.1) * 0.56 + vnoise(vWPos.xz * 0.93) * 0.28 + vnoise(vWPos.xz * 4.7) * 0.16;
    wetK += smoothstep(0.34, 0.60, damp + (0.5 - s.h) * 0.14) * 0.72;
    #ifdef PUDDLES
      waterK = smoothstep(0.0, 0.09, depth);
      float film = smoothstep(0.0, 0.75, depth);
      // Мутная дождевая вода: дно видно у берега, в глубине его закрывает взвесь.
      s.color *= mix(vec3(1.0), vec3(0.36, 0.35, 0.31), film * 0.9);
    #endif
    {
      // Мокрая крошка бликует зерном: плёнка лежит в порах, верхушки камней ловят небо каждая под своим углом.
      // Мелкий рельеф вдали усредняют mip-уровни, поэтому то же зерно берём крупнее — иначе отблеск выглядит полиэтиленом.
      vec4 gr = texture2D(aNrh, rot(vWPos.xz) / aSize * 0.29);
      float far = smoothstep(1.2, 3.5, camDist), gk = clamp(wetK, 0.0, 1.0) * (1.0 - waterK) * (1.0 - 0.6 * smoothstep(14.0, 45.0, camDist));
      float grain = mix(s.h, gr.a, far);
      s.n.xy += (gr.xy * 2.0 - 1.0) * 0.42 * gk * far;
      surfaceGloss *= mix(1.0, 0.22 + 1.45 * smoothstep(0.30, 0.74, grain), 0.72 * gk);
      s.rough = clamp(s.rough + (0.5 - grain) * 0.30 * gk, 0.03, 1.0);
    }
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
  s.color *= mix(1.0, 0.46, wetK * smoothstep(0.25, 0.8, s.rough) * (1.0 - 0.75 * dirtK));
  s.rough = mix(s.rough, max(0.30, s.rough * 0.48), wetK);
  vec2 ripple = vec2(0.0);
  #ifdef PUDDLES
    if (waterK > 0.0) {
      vec2 rp = vWPos.xz * 7.0;
      ripple = (vec2(vnoise(rp + uTime * vec2(0.9, 0.35)), vnoise(rp.yx + uTime * vec2(-0.5, 0.8))) - 0.5) * 0.0019;
      s.n.xy = mix(s.n.xy, ripple, waterK);
      s.rough = mix(s.rough, 0.03, waterK);
    }
  #endif
  #ifdef ATLAS
    float surfaceAO = vPaint.r * s.h;
    #ifdef CAR
    {
      // Кузов: лак блестит, но на горизонталях лежит пыль, низ и колёса в засохшей грязи, после дождя — капли.
      vec3 wN = normalize(vWNormal);
      float grain = vnoise(vWPos.xz * 31.0 + vWPos.y * 23.0) * 0.5 + vnoise(vWPos.xz * 7.0 + vWPos.y * 5.0) * 0.5;
      float lacquer = smoothstep(0.72, 0.42, s.rough);
      s.rough = mix(s.rough, 0.10 + 0.30 * s.rough, lacquer);
      float dust = clamp(0.10 + 0.22 * max(0.0, wN.y) + 0.95 * vPaint.g, 0.0, 1.0) * smoothstep(0.18, 0.75, grain + vPaint.g * 0.7);
      s.color = mix(max(s.color, vec3(0.012)), vec3(0.135, 0.115, 0.090), dust * 0.62);
      s.rough = mix(s.rough, 0.82, dust * 0.75);
      if (camDist < 3.2 && wN.y > 0.35) { // капли собираются на капоте и крыше
        vec2 g = vWPos.xz * 95.0, id = floor(g), q = fract(g) - 0.5;
        float r0 = hash12(id), rad = 0.08 + 0.26 * r0 * r0;
        q -= (vec2(hash12(id + 7.0), hash12(id + 13.0)) - 0.5) * (0.9 - 2.0 * rad);
        float dd = length(q), on = step(0.62, hash12(id + 3.0)) * smoothstep(3.2, 1.3, camDist);
        float bead = smoothstep(rad, rad * 0.75, dd) * on;
        gN = normalize(gN + vec3(q.x, 0.0, q.y) / rad * 0.45 * bead);
        s.rough = mix(s.rough, 0.10, bead); s.color *= 1.0 - 0.10 * bead;
      }
    }
    #endif
    surfaceSunOcclusion = 1.0;
    float atlasMetal = texture2D(aColor, muv / aSize).a;
  #else
  surfaceGloss *= contact;
  float surfaceAO = vPaint.r * contact * mix(0.62 + 0.38 * smoothstep(0.0, 0.6, s.h), 1.0, waterK);
  surfaceSunOcclusion *= min(mix(1.0, contact, 0.5), smoothstep(0.24, 0.62, contact)) * mix(0.74 + 0.26 * smoothstep(0.05, 0.5, s.h), 1.0, waterK);
  #endif
  #ifdef INDOOR
    if (vBase > 0.1 && vBase < 0.5) surfaceSunOcclusion = 0.0; // в теневой модели дома окон нет: солнце на полу комнаты было бы ошибкой
  #endif
  float specularOpen = uRough.z;
  diffuseColor.rgb = s.color;
  #ifdef CRACK_LIP
    float lipT = (vPaint.a - 0.5) * 2.0; // 0 — у вырезанного края, 1 — над щелью
    if (lipT > 0.01) {
      float stone = clamp((vnoise(vMUv * 118.0) * 0.50 + vnoise(vMUv * 271.0) * 0.22 + grainH * 0.40 - 0.56) * 2.0 + 0.56, 0.0, 1.12);
      float keep = stone - lipT * 1.14;
      diffuseColor.rgb *= mix(0.42, 1.0, smoothstep(0.0, 0.24, keep));
      surfaceGloss *= 1.0 - 0.85 * lipT; // мокрый блеск на самой кромке выглядел бы белой каймой
      #ifdef ALPHA_TO_COVERAGE
        diffuseColor.a = clamp(keep / max(fwidth(keep), 1e-4) + 0.5, 0.0, 1.0);
        if (diffuseColor.a <= 0.0) discard;
      #else
        if (keep < 0.0) discard;
      #endif
    }
  #endif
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
    refl *= mix(0.15 + 0.85 * contact, 1.0, waterK * 0.6); // под машиной мокрый асфальт видит днище, а не небо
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
  mat.alphaToCoverage = !!spec.lip;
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
  if (spec.d) defs['LAYER_D'] = 1;
  if (spec.blend === 'wall') defs['BLEND_WALL'] = 1;
  if (spec.blend === 'ground') defs['BLEND_GROUND'] = 1;
  if (spec.blend === 'soil') defs['BLEND_SOIL'] = 1;
  if (spec.indoor) defs['INDOOR'] = 1;
  if (spec.wire) defs['WIRE'] = 1;
  if (spec.lip) defs['CRACK_LIP'] = 1;
  if (spec.blend === 'rust') defs['BLEND_RUST'] = 1;
  if (spec.blend === 'moss') defs['BLEND_MOSS'] = 1;
  if (spec.antiTile) defs['ANTI_TILE'] = 1;
  if (spec.puddles) defs['PUDDLES'] = 1;
  if (planar) defs['PLANAR_REFLECT'] = 1;
  if (spec.atlas) defs['ATLAS'] = 1;
  if (spec.name.startsWith('bark_')) defs['BARK'] = 1;
  if (spec.name.startsWith('car_')) defs['CAR'] = defs['SURROUND'] = 1;
  if (spec.vertexTint) defs['VERTEX_TINT'] = 1;
  if (spec.detail !== false && sh.detail) defs['DETAIL'] = 1;
  if (spec.parallax && sh.parallax) { defs['PARALLAX'] = 1; defs['PARALLAX_DEPTH'] = (spec.depth ?? 0.004).toFixed(4); }
  mat.defines = { ...mat.defines, ...defs };

  const [ro, rm] = spec.rough ?? [0, 1];
  const uniforms: Record<string, IUniform> = {
    aColor: { value: spec.a.color }, aNrh: { value: spec.a.nrh }, aSize: { value: spec.a.size },
    uTint: { value: new Color(spec.tint ?? 0xffffff).multiplyScalar(spec.gain ?? 1) }, uTintB: { value: new Color(spec.tintB ?? 0xffffff) },
    uRough: { value: new Vector4(spec.normal ?? 1, 0, spec.specularOpen ?? 0, spec.wet ?? 0) },
  };
  if (spec.b) Object.assign(uniforms, { bColor: { value: spec.b.color }, bNrh: { value: spec.b.nrh }, bSize: { value: spec.b.size } });
  if (spec.c) Object.assign(uniforms, { cColor: { value: spec.c.color }, cNrh: { value: spec.c.nrh }, cSize: { value: spec.c.size } });
  if (spec.d) Object.assign(uniforms, { dColor: { value: spec.d.color }, dNrh: { value: spec.d.nrh }, dSize: { value: spec.d.size } });
  if (spec.mask) uniforms['uMask'] = { value: spec.mask };

  mat.onBeforeCompile = (shader: WebGLProgramParametersWithUniforms) => {
    Object.assign(shader.uniforms, sh.light, sh.extra, uniforms);
    shader.vertexShader = must(shader.vertexShader, '#include <common>', `#include <common>\nattribute vec4 paint;\nattribute vec4 tint;\n${VERT_PARS}`);
    shader.vertexShader = must(shader.vertexShader, '#include <project_vertex>', VERT_MAIN);
    // Земля сама тени не бросает, значит и сдвиг против самозатенения ей не нужен: иначе между предметом и его тенью остаётся светлая щель.
    if (spec.light === 'ground') shader.vertexShader = must(shader.vertexShader, '#include <shadowmap_vertex>', ShaderChunk.shadowmap_vertex.replaceAll('directionalLightShadow.shadowNormalBias', '0.0').replaceAll('directionalLightShadows[ i ].shadowNormalBias', '0.0'));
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
