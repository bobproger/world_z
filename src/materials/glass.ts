import { Color, MeshStandardMaterial, ShaderChunk, type IUniform, type Texture, type WebGLProgramParametersWithUniforms } from 'three';
import { LIGHT_PARS, must, patchLighting } from './lighting';
import type { SurfaceShared } from './surface';

const VNOISE = /* glsl */ `
float vh(vec2 p) { vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float vnoise(vec2 p) { vec2 i = floor(p), q = fract(p); q = q * q * (3.0 - 2.0 * q); return mix(mix(vh(i), vh(i + vec2(1.0, 0.0)), q.x), mix(vh(i + vec2(0.0, 1.0)), vh(i + 1.0), q.x), q.y); }`;

/**
 * Оконное стекло: за ним неглубокая комната, рассчитанная в шейдере (interior mapping),
 * занавески и жалюзи по индивидуальной вариации окна, пыль и подтёки меняют шероховатость.
 * uv — метры внутри проёма, paint: R затенение, G загрязнение, B тип занавески, A номер квартиры.
 */
export function createWindowGlass(dirt: Texture, plant: Texture, sh: SurfaceShared, env: Texture | null): MeshStandardMaterial {
  const mat = new MeshStandardMaterial({ name: 'glass_window', roughness: 0.05, metalness: 0, color: new Color(1, 1, 1) });
  if (env) mat.envMap = env;
  mat.envMapIntensity = 1;
  mat.defines = { ...mat.defines, LIT_PROBE: 1, SURROUND: 1, OWN_SUN_DIR: 1, SUN_TAPS: sh.sunTaps };
  const u: Record<string, IUniform> = { uDirt: { value: dirt }, uPlant: { value: plant }, uCam: sh.light.uCam };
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
      varying vec3 vWNormal; varying vec2 vMUv; varying vec4 vPaint; varying vec2 vOpen; uniform sampler2D uDirt; uniform sampler2D uPlant; uniform vec3 uCam; uniform vec3 uSunDir;\n${LIGHT_PARS}\n${VNOISE}
      float h11(float p) { p = fract(p * 0.1031); p *= p + 33.33; p *= p + p; return fract(p); }
      float n21(vec2 p) { vec2 i = floor(p), q = fract(p); q = q * q * (3.0 - 2.0 * q); float a = h11(i.x + i.y * 57.0), b = h11(i.x + 1.0 + i.y * 57.0), c = h11(i.x + i.y * 57.0 + 57.0), e = h11(i.x + i.y * 57.0 + 58.0); return mix(mix(a, b, q.x), mix(c, e, q.x), q.y); }
      float slab(vec2 p, vec2 a, vec2 b) { vec2 q = step(a, p) * step(p, b); return q.x * q.y; }
      // Комната за стеклом: обои, пол, потолок, шкаф, картина, дверь, лампа. Луч идёт до первой стенки, мебель стоит на ней.
      vec3 roomColor(vec2 uv, vec2 size, vec3 d, float id) {
        vec3 room = vec3(max(size.x + 1.3, 2.8), 2.55, 3.0 + 1.6 * h11(id * 6.1));
        vec3 o = vec3(uv.x - size.x * 0.5 + room.x * 0.5, uv.y + 0.85, 0.0);
        vec3 t = (step(vec3(0.0), d) * room - o) / (d + vec3(1e-4));
        float k = min(t.x, min(t.y, t.z)); vec3 p = o + d * k;
        float h1 = h11(id * 7.3), h2 = h11(id * 3.1), h3 = h11(id * 1.9);
        vec3 wall = mix(mix(vec3(0.52, 0.44, 0.32), vec3(0.44, 0.47, 0.42), h1), vec3(0.55, 0.50, 0.46), h2);
        vec3 c;
        if (k == t.y) c = d.y > 0.0 ? vec3(0.70) : mix(vec3(0.26, 0.15, 0.08), vec3(0.34, 0.10, 0.08), step(0.55, h2) * step(abs(p.x - room.x * 0.5), 0.8) * step(abs(p.z - 1.6), 1.0));
        else {
          vec2 w = k == t.z ? p.xy : p.zy;
          float paper = 0.5 + 0.5 * sin(w.x * mix(28.0, 62.0, h3)) * sin(w.y * mix(9.0, 40.0, h1) * step(0.4, h2) + 1.5);
          c = wall * (0.86 + 0.18 * paper);
          c = mix(c, vec3(0.30, 0.20, 0.12), step(w.y, 0.09));
          if (k == t.z) {
            float cx = room.x * (0.22 + 0.56 * h1), hh = mix(0.8, 2.15, step(0.45, h3));
            float cup = slab(w, vec2(cx - 0.62, 0.0), vec2(cx + 0.62, hh));
            vec3 wood = mix(vec3(0.22, 0.12, 0.06), vec3(0.42, 0.30, 0.19), h2) * (0.85 + 0.15 * sin(w.y * 90.0 + sin(w.x * 7.0)));
            wood *= 1.0 - 0.6 * smoothstep(0.012, 0.004, abs(fract((w.x - cx) / 0.62) - 0.5) * 0.62);
            c = mix(c, wood, cup);
            float px = room.x * (0.78 - 0.56 * h1);
            float pic = slab(w, vec2(px - 0.30, 1.35), vec2(px + 0.30, 1.80)), pin = slab(w, vec2(px - 0.26, 1.39), vec2(px + 0.26, 1.76));
            c = mix(c, mix(vec3(0.16, 0.10, 0.05), vec3(0.20, 0.28, 0.26) * (0.7 + 0.6 * n21(w * 9.0 + id)), pin), pic * step(0.35, h2) * (1.0 - cup));
          } else if (h2 > 0.4) c = mix(c, vec3(0.50, 0.46, 0.40) * 0.8, slab(w, vec2(1.5, 0.0), vec2(2.35, 2.02)));
        }
        // Плафон под потолком
        vec3 lc = vec3(room.x * 0.5, room.y - 0.34, 1.5) - o; vec3 dn = normalize(d); float b = dot(lc, dn), rr = dot(lc, lc) - b * b;
        c = mix(c, vec3(0.80, 0.76, 0.66), smoothstep(0.030, 0.024, rr) * step(b, k * length(d)));
        // Дневной свет входит через окно и быстро гаснет в глубине
        return c * (0.10 + 0.62 * exp(-p.z * 0.80));
      }
      // Предметы на подоконнике: горшок с цветком, банка, стопка.
      vec4 sillThing(vec2 q, vec2 size, float id) {
        vec4 r = vec4(0.0);
        for (int i = 0; i < 3; i++) {
          float s = id * 5.3 + float(i) * 17.0, on = step(h11(s), 0.42);
          float x = size.x * (0.14 + 0.72 * h11(s + 3.0)), sc = 0.75 + 0.55 * h11(s + 5.0);
          vec2 p = vec2(q.x - x, q.y - 0.02) / sc;
          float pot = step(0.0, p.y) * step(p.y, 0.13) * step(abs(p.x), 0.058 + p.y * 0.22);
          // Зелень — настоящие листья из атласа деревьев: одно из четырёх скоплений, растущее из горшка.
          vec2 lu = vec2(p.x / 0.44 + 0.5, (p.y - 0.10) / 0.44);
          vec2 cell = floor(vec2(h11(s + 11.0), h11(s + 13.0)) * 2.0) * 0.25 + 0.5;
          vec4 lt = texture2D(uPlant, cell + vec2(h11(s + 17.0) > 0.5 ? lu.x : 1.0 - lu.x, 1.0 - lu.y) * 0.25);
          float leaf = smoothstep(0.30, 0.55, lt.a) * slab(lu, vec2(0.01), vec2(0.99));
          vec3 pc = mix(vec3(0.40, 0.17, 0.09), vec3(0.50, 0.48, 0.42), step(0.5, h11(s + 7.0))) * (0.75 + 0.4 * smoothstep(-0.07, 0.03, p.x));
          vec3 lc = lt.rgb * mix(vec3(1.5, 1.6, 1.3), vec3(2.2, 2.0, 1.6), h11(s + 19.0));
          r = mix(r, vec4(pc, 1.0), pot * on * (1.0 - r.a)); r = mix(r, vec4(lc, 1.0), leaf * on * (1.0 - r.a));
        }
        return r;
      }`);
    f = must(f, '#include <map_fragment>', /* glsl */ `
      vec3 V = normalize(vWPos - uCam); vec3 N = normalize(vWNormal);
      vec3 T = normalize(vec3(N.z, 0.0, -N.x) + vec3(1e-5));
      vec3 d = vec3(dot(V, T), V.y, max(0.05, -dot(V, N)));
      float id = floor(vPaint.a * 255.0 + 0.5); float kind = floor(vPaint.b * 7.0 + 0.5);
      vec3 inside = roomColor(vMUv, vOpen, d, id);
      vec4 sill = sillThing(vMUv + d.xy / d.z * 0.10, vOpen, id);
      // Занавеска висит в 16 см за стеклом, поэтому сдвигается относительно рамы.
      vec2 cu = vMUv + d.xy / d.z * 0.16;
      float fr1 = 30.0 + 26.0 * h11(id * 1.7);
      float ph = cu.x * fr1 + sin(cu.x * 5.3 + id) * 1.9 + sin(cu.y * 1.1 + id) * 0.5;
      float fold = 0.5 + 0.34 * sin(ph) + 0.16 * sin(ph * 2.3 + 1.0);
      float pick = h11(id * 2.9);
      vec3 cloth = pick < 0.28 ? vec3(0.66, 0.60, 0.50) : pick < 0.46 ? vec3(0.46, 0.27, 0.20) : pick < 0.60 ? vec3(0.27, 0.36, 0.38) : pick < 0.74 ? vec3(0.55, 0.50, 0.26) : pick < 0.88 ? vec3(0.42, 0.44, 0.34) : vec3(0.60, 0.42, 0.40);
      cloth *= 0.90 + 0.20 * smoothstep(0.45, 0.62, n21(cu * vec2(22.0, 16.0) + id));
      float gap = 0.10 + 0.32 * h11(id * 9.1), lean = (h11(id * 8.3) - 0.5) * 0.10;
      float side = abs(cu.x / vOpen.x - 0.5 + lean);
      float hem = 0.03 + 0.10 * h11(id * 4.1) * step(0.6, h11(id * 3.3));
      vec3 lace = vec3(0.78, 0.77, 0.73);
      float net = 0.78 + 0.22 * smoothstep(0.35, 0.65, n21(cu * vec2(30.0, 26.0) + id * 3.0));
      float tulle = 0.0, cover = 0.0;
      if (kind > 0.5 && kind < 2.5) tulle = (0.60 + 0.30 * fold) * net * step(hem, cu.y);
      else if (kind < 4.5 && kind > 2.5) { cover = smoothstep(gap - 0.012, gap + 0.012, side + 0.012 * sin(cu.y * 5.0 + id)); tulle = step(0.45, h11(id * 6.7)) * (0.58 + 0.30 * fold) * net * step(hem, cu.y); }
      else if (kind < 5.5 && kind > 4.5) { float sl = fract(cu.y * 38.0); cover = smoothstep(0.18, 0.3, sl) * step(vOpen.y * 0.55 * h11(id * 7.9), cu.y); cloth = vec3(0.62) * (0.7 + 0.5 * sl); fold = 0.6; }
      else if (kind > 5.5 && kind < 6.5) { cover = smoothstep(0.0, 0.01, 0.42 - cu.y / vOpen.y); cloth = vec3(0.70, 0.67, 0.60); }
      inside = mix(inside, lace * (0.34 + 0.40 * fold), tulle);
      inside = mix(inside, cloth * (0.26 + 0.48 * fold), cover);
      inside = mix(inside, sill.rgb * 0.62, sill.a * step(0.02, 1.0 - cover * 0.5));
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
      { // Занавеска и комната освещены тем же небом и солнцем, что и фасад, минус два прохода через стекло.
        vec3 amb = bakedIrradiance(vWPos, N);
        #if NUM_DIR_LIGHTS > 0
          amb += directionalLights[0].color * max(0.0, dot(N, uSunDir)) * staticSun(vWPos, N) * 0.75;
        #endif
        float graze = 1.0 - pow(1.0 - saturate(-dot(V, N)), 4.0);
        outgoingLight += inside * amb * (1.0 - film) * graze * 0.245; }
      #include <opaque_fragment>`);
    s.fragmentShader = f;
  };
  mat.customProgramCacheKey = () => `glass:${sh.sunTaps}`;
  return mat;
}

/** Автомобильное стекло: салон виден сквозь него, под острым углом оно почти зеркальное. */
export function createCarGlass(sh: SurfaceShared): MeshStandardMaterial {
  const mat = new MeshStandardMaterial({ name: 'glass_car', roughness: 0.035, metalness: 0, color: new Color(0.012, 0.014, 0.014), transparent: true, depthWrite: false });
  mat.defines = { ...mat.defines, LIT_PROBE: 1, SURROUND: 1, SUN_TAPS: sh.sunTaps };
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
    f = must(f, '#include <common>', `#include <common>\n${LIGHT_PARS}\n${VNOISE}`);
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
