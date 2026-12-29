/**
 * Дальние деревья. Рисунок листьев и веток — чёткие снимки породы со всех сторон, сделанные самой игрой (tools/bake/capture.mjs);
 * свет — мягкая карта, снятая с каждого дерева на его месте: у каждого своя тень от соседей и домов. Два соседних снимка смешиваются,
 * поэтому при обходе дерево поворачивается плавно. Ближе двадцати метров вместо снимка стоят настоящие ветки и листья.
 */
export const CROWN_VERT = /* glsl */ `
#define ROW(k) texelFetch(uDraw, ivec2(k, gl_VertexID >> 2), 0)
#define TURN 0.15915494
uniform vec4 uShots[4];           // дерево и куст: столбцы, ряды, сторон, первый слой — для рисунка и для света
out highp vec4 vUv;               // место на двух снимках рисунка
out highp vec4 vLv;               // место на двух картах света
flat out highp vec4 vLayer;
out mediump vec4 vMix;            // доля второго снимка, второй карты, проявление, дымка
vec4 place(vec4 s, float first, float turn, vec2 t, out vec2 layer, out float f) {
  float x = fract(turn + 1.0) * s.z, k0 = floor(x); f = x - k0;
  vec2 i = first + vec2(k0, mod(k0 + 1.0, s.z)), page = floor((i + 0.5) / (s.x * s.y)), in1 = i - page * s.x * s.y;
  vec2 row = floor((in1 + 0.5) / s.x), col = in1 - row * s.x;
  layer = s.w + page;
  return vec4((vec2(col.x, row.x) + t) / s.xy, (vec2(col.y, row.y) + t) / s.xy);
}
void main() {
  vec4 a = ROW(0), b = ROW(1), c = ROW(2);  // x, y, z, половина ширины | низ, верх, поворот, проявление (у куста +2) | первый снимок, первая карта, наклон
  vec2 q = vec2((gl_VertexID & 3) == 1 || (gl_VertexID & 3) == 2 ? 1.0 : -1.0, (gl_VertexID & 3) >= 2 ? 1.0 : 0.0);
  int k = b.w > 1.5 ? 2 : 0;
  vec2 d = normalize(uCam.xz - a.xz), right = vec2(d.y, -d.x);
  float y = mix(b.x, b.y, q.y), turn = atan(d.x, d.y) * TURN;
  vec2 lean = c.zw * y;
  vec3 w = vec3(a.x, a.y + y, a.z); w.xz += right * (q.x * a.w) + lean;
  w.xz += vec2(sin(uTime * 1.3 + a.x), cos(uTime * 1.1 + a.z)) * q.y * b.y * 0.009;
  vec2 t = vec2(q.x * 0.5 + 0.5, 1.0 - q.y), l0, l1; float f0, f1;
  vUv = place(uShots[k], c.x, turn - b.z, t, l0, f0);
  vLv = place(uShots[k + 1], c.y, turn, t + vec2(dot(lean, right) / a.w * 0.5, 0.0), l1, f1);
  vLayer = vec4(l0, l1);
  vMix = vec4(f0, f1, k == 2 ? b.w - 2.0 : b.w, haze(w));
  gl_Position = project(w);
}`;

export const CROWN_FRAG = /* glsl */ `
in highp vec4 vUv;
in highp vec4 vLv;
flat in highp vec4 vLayer;
in mediump vec4 vMix;
uniform sampler2DArray uCrowns;
uniform sampler2DArray uCrownLight;
uniform float uCut;
void main() {
  vec4 a = texture(uCrowns, vec3(vUv.xy, vLayer.x)), b = texture(uCrowns, vec3(vUv.zw, vLayer.y));
  float wa = a.a * (1.0 - vMix.x), wb = b.a * vMix.x, w = wa + wb;
#ifdef MIRROR
  if (w * vMix.z < 0.5) discard;
#else
  if (w * vMix.z < uCut) discard;
#endif
  vec3 l = mix(texture(uCrownLight, vec3(vLv.xy, vLayer.z)).rgb, texture(uCrownLight, vec3(vLv.zw, vLayer.w)).rgb, vMix.y);
  vec3 c = (a.rgb * a.rgb * wa + b.rgb * b.rgb * wb) * (4.0 / w) * (l * l * 4.0);
  // Прозрачность уходит в покрытие отсчётов сглаживания: край кроны мягкий, а сортировать и смешивать слои не нужно.
  outColor = vec4(develop(mix(foliage(c), uHaze, vMix.w)), clamp(w * vMix.z * 1.25 - 0.06, 0.0, 1.0));
}`;
