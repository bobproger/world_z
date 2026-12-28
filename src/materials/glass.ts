import { Color, MeshStandardMaterial, ShaderChunk, type IUniform, type Texture, type WebGLProgramParametersWithUniforms } from 'three';
import { LIGHT_PARS, must, patchLighting } from './lighting';
import type { SurfaceShared } from './surface';

/**
 * Оконное стекло: за ним неглубокая комната, рассчитанная в шейдере (interior mapping),
 * занавески и жалюзи по индивидуальной вариации окна, пыль и подтёки меняют шероховатость.
 * uv — метры внутри проёма, paint: R затенение, G загрязнение, B тип занавески, A номер квартиры.
 */
export function createWindowGlass(dirt: Texture, sh: SurfaceShared, env: Texture | null): MeshStandardMaterial {
  const mat = new MeshStandardMaterial({ name: 'glass_window', roughness: 0.05, metalness: 0, color: new Color(1, 1, 1) });
  if (env) mat.envMap = env;
  mat.envMapIntensity = 1;
  mat.defines = { ...mat.defines, LIT_PROBE: 1, SUN_TAPS: sh.sunTaps };
  const u: Record<string, IUniform> = { uDirt: { value: dirt }, uCam: sh.light.uCam };
  mat.onBeforeCompile = (s: WebGLProgramParametersWithUniforms) => {
    Object.assign(s.uniforms, sh.light, u);
    s.vertexShader = must(s.vertexShader, '#include <common>', `#include <common>
      attribute vec4 paint; attribute vec2 uv1; varying vec3 vWPos; varying vec3 vWNormal; varying vec2 vMUv; varying vec4 vPaint; varying vec2 vOpen;`);
    s.vertexShader = must(s.vertexShader, '#include <project_vertex>', `#include <project_vertex>
      { vec4 wp = vec4(transformed, 1.0);
        #ifdef USE_INSTANCING
          wp = instanceMatrix * wp;
        #endif
        vWPos = (modelMatrix * wp).xyz; vWNormal = normalize(mat3(modelMatrix) * objectNormal); vMUv = uv; vPaint = paint; vOpen = uv1; }`);
    let f = s.fragmentShader;
    f = must(f, '#include <common>', `#include <common>
      varying vec3 vWNormal; varying vec2 vMUv; varying vec4 vPaint; varying vec2 vOpen; uniform sampler2D uDirt; uniform vec3 uCam;\n${LIGHT_PARS}
      float h11(float p) { p = fract(p * 0.1031); p *= p + 33.33; p *= p + p; return fract(p); }
      vec3 roomColor(vec2 uv, vec2 size, vec3 d, float id) {
        // Луч идёт внутрь комнаты 3,2 м глубиной до первой из пяти стенок.
        vec3 room = vec3(max(size.x + 1.1, 2.6), 2.5, 3.2);
        vec3 o = vec3(uv.x - size.x * 0.5 + room.x * 0.5, uv.y + 0.85, 0.0);
        vec3 t = (step(vec3(0.0), d) * room - o) / (d + vec3(1e-4));
        float k = min(t.x, min(t.y, t.z)); vec3 p = o + d * k;
        vec3 wall = mix(vec3(0.42, 0.38, 0.31), vec3(0.36, 0.40, 0.38), h11(id * 7.3));
        vec3 c = k == t.y ? (d.y > 0.0 ? vec3(0.62) : vec3(0.20, 0.13, 0.08)) : wall;
        // Простая мебель: тёмный силуэт у дальней стены.
        if (k == t.z && p.y < 0.9 + h11(id * 3.1) * 1.1 && abs(p.x - room.x * (0.25 + 0.5 * h11(id))) < 0.7) c = vec3(0.16, 0.11, 0.08);
        return c * exp(-p.z * 0.72) * 0.55;
      }`);
    f = must(f, '#include <map_fragment>', /* glsl */ `
      vec3 V = normalize(vWPos - uCam); vec3 N = normalize(vWNormal);
      vec3 T = normalize(vec3(N.z, 0.0, -N.x) + vec3(1e-5));
      vec3 d = vec3(dot(V, T), V.y, max(0.05, -dot(V, N)));
      float id = floor(vPaint.a * 255.0 + 0.5); float kind = floor(vPaint.b * 7.0 + 0.5);
      vec3 inside = roomColor(vMUv, vOpen, d, id);
      // Занавеска висит в 12 см за стеклом, поэтому сдвигается относительно рамы.
      vec2 cu = vMUv + d.xy / d.z * 0.12;
      float fold = 0.5 + 0.5 * sin(cu.x * (38.0 + 20.0 * h11(id * 1.7)) + sin(cu.y * 1.3) * 0.9 + 2.0 * sin(cu.x * 7.0));
      vec3 cloth = mix(vec3(0.62, 0.60, 0.55), mix(vec3(0.50, 0.33, 0.24), vec3(0.30, 0.38, 0.40), h11(id * 5.7)), step(0.55, h11(id * 2.9)));
      float gap = 0.12 + 0.34 * h11(id * 9.1);
      float side = abs(cu.x / vOpen.x - 0.5);
      float cover = 0.0;
      if (kind > 0.5 && kind < 2.5) cover = 0.72 - 0.25 * fold;                                  // тюль
      else if (kind < 4.5 && kind > 2.5) cover = smoothstep(gap - 0.01, gap + 0.01, side);        // шторы
      else if (kind < 5.5 && kind > 4.5) { float sl = fract(cu.y * 38.0); cover = smoothstep(0.18, 0.3, sl); cloth = vec3(0.60) * (0.7 + 0.5 * sl); fold = 0.6; } // жалюзи
      vec3 lit = cloth * (0.38 + 0.42 * fold) * 0.34;
      inside = mix(inside, lit, cover);
      vec4 dt = texture2D(uDirt, vMUv * vec2(0.55, 0.42) + vec2(id * 0.37, id * 0.61));
      float streak = smoothstep(0.45, 0.9, dt.r) * (0.25 + 0.75 * vPaint.g);
      float corner = smoothstep(0.42, 0.5, max(abs(vMUv.x / vOpen.x - 0.5), abs(vMUv.y / vOpen.y - 0.5))) * vPaint.g;
      float film = clamp(streak * 0.30 + corner * 0.38, 0.0, 0.6);
      diffuseColor.rgb = vec3(0.34, 0.32, 0.28) * film;
      float surfaceAO = 1.0; float surfaceSunOcclusion = 1.0; float specularOpen = 0.30; vec3 leafTransmission = vec3(0.0);`);
    f = must(f, '#include <roughnessmap_fragment>', 'float roughnessFactor = 0.03 + film * 0.55;');
    // Лёгкая волнистость старого стекла ломает отражение, у каждого окна по-своему.
    f = must(f, '#include <normal_fragment_begin>', `#include <normal_fragment_begin>
      { vec2 w = vec2(sin(vMUv.x * 5.1 + id) + 0.6 * sin(vMUv.y * 9.7 + id * 2.0), sin(vMUv.y * 4.3 + id * 1.3)) * 0.0045 + (h11(id * 4.4) - 0.5) * vec2(0.02, 0.012);
        normal = normalize(normal + (viewMatrix * vec4(T * w.x + vec3(0.0, w.y, 0.0), 0.0)).xyz); }`);
    f = patchLighting(f, (n) => ShaderChunk[n as keyof typeof ShaderChunk]);
    f = must(f, '#include <opaque_fragment>', `
      { float amb = luminance(bakedIrradiance(vWPos, N)); outgoingLight += inside * amb * (1.0 - film) * 0.42; }
      #include <opaque_fragment>`);
    s.fragmentShader = f;
  };
  mat.customProgramCacheKey = () => `glass:${sh.sunTaps}`;
  return mat;
}

/** Автомобильное стекло: салон виден сквозь него, под острым углом оно почти зеркальное. */
export function createCarGlass(sh: SurfaceShared): MeshStandardMaterial {
  const mat = new MeshStandardMaterial({ name: 'glass_car', roughness: 0.035, metalness: 0, color: new Color(0.012, 0.014, 0.014), transparent: true, depthWrite: false });
  mat.defines = { ...mat.defines, LIT_PROBE: 1, SUN_TAPS: sh.sunTaps };
  mat.onBeforeCompile = (s: WebGLProgramParametersWithUniforms) => {
    Object.assign(s.uniforms, sh.light);
    s.vertexShader = must(s.vertexShader, '#include <common>', '#include <common>\nvarying vec3 vWPos;');
    s.vertexShader = must(s.vertexShader, '#include <project_vertex>', `#include <project_vertex>
      { vec4 wp = vec4(transformed, 1.0);
        #ifdef USE_INSTANCING
          wp = instanceMatrix * wp;
        #endif
        vWPos = (modelMatrix * wp).xyz; }`);
    let f = s.fragmentShader;
    f = must(f, '#include <common>', `#include <common>\n${LIGHT_PARS}`);
    f = must(f, '#include <map_fragment>', 'float surfaceAO = 1.0; float surfaceSunOcclusion = 1.0; float specularOpen = 0.35; vec3 leafTransmission = vec3(0.0);');
    f = patchLighting(f, (n) => ShaderChunk[n as keyof typeof ShaderChunk]);
    // Отражение не должно слабеть вместе с прозрачностью, поэтому делится на итоговую альфу.
    f = must(f, '#include <opaque_fragment>', `
      { float fr = pow(1.0 - saturate(dot(normal, geometryViewDir)), 5.0);
        diffuseColor.a = mix(0.52, 1.0, fr); outgoingLight /= diffuseColor.a; }
      #include <opaque_fragment>`);
    s.fragmentShader = f;
  };
  mat.customProgramCacheKey = () => `carglass:${sh.sunTaps}`;
  return mat;
}
