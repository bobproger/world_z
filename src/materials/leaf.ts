/** Листва — непрозрачные отдельные листья. Всё о листе лежит в 16 байтах текстуры, свет посчитан трассировкой для каждого листа каждого дерева. */
export const TREE_COMMON = /* glsl */ `
uniform highp usampler2D uLeaf;
uniform sampler2D uShape;
uniform sampler2D uTreeLight;
uniform vec3 uSunDir;
uniform vec3 uSunRad;
vec2 treeLight(int i) { return texelFetch(uTreeLight, ivec2(i & 4095, i >> 12), 0).rg; }
vec3 fromOct(vec2 e) { vec3 v = vec3(e, 1.0 - abs(e.x) - abs(e.y)); if (v.z < 0.0) v.xy = (1.0 - abs(v.yx)) * vec2(v.x < 0.0 ? -1.0 : 1.0, v.y < 0.0 ? -1.0 : 1.0); return normalize(v); }
`;

export const LEAF_VERT = TREE_COMMON + /* glsl */ `
out highp vec2 vUv;
out mediump vec4 vLight;
void main() {
  vec4 a = DRAW(0), q = DRAW(1), b = DRAW(2), c = DRAW(3), t = DRAW(4);
#ifdef RICH
  int id = gl_VertexID >> 3, pt = gl_VertexID & 7;
#else
  int id = gl_VertexID >> 2, pt = (gl_VertexID & 3) * 2;
#endif
  int L = int(c.x) + id;
  uvec4 d = texelFetch(uLeaf, ivec2(L & 4095, L >> 12), 0);
  vec3 p = vec3(d.x & 65535u, d.x >> 16, d.y & 65535u) * (b.w / 65535.0) + b.xyz;
  float size = float((d.y >> 16) & 255u) * (0.25 / 255.0);
  ivec4 oi = ivec4(int(d.z << 24) >> 24, int(d.z << 16) >> 24, int(d.z << 8) >> 24, int(d.z) >> 24);
  vec4 o = vec4(oi) / 127.0, r = vec4(d.w & 255u, (d.w >> 8) & 255u, (d.w >> 16) & 255u, d.w >> 24) / 255.0;
  vec3 dir = fromOct(o.xy), n = fromOct(o.zw), lat = cross(dir, n);
  vec4 s = texelFetch(uShape, ivec2(pt, int(d.y >> 24)), 0);
  // Последние листья набора ужимаются до нуля: число листьев меняется с расстоянием без рывка.
  size *= c.z * clamp((c.w - float(id)) * 8.0 / c.w, 0.0, 1.0);
#ifndef RICH
  s.z *= 1.22;                      // четырёхугольник уже настоящего листа
#endif
  p += (dir * s.w + lat * s.z + n * (abs(s.z) * 0.3 - 0.16 * s.w * s.w)) * size;
  vec3 w = turn(q, p * a.w) + a.xyz;
  float sway = t.w * (0.4 + r.x);
  w.xz += vec2(sin(uTime * 1.3 + a.x + p.y * 0.7), cos(uTime * 1.1 + a.z + p.x * 0.6)) * sway * 0.018 * p.y;
  w += turn(q, n) * (sin(uTime * (3.0 + r.y * 3.0) + r.x * 6.283) * sway * size * 0.35 * s.w);
  vec3 nw = turn(q, n), v = normalize(uCam - w);
  if (dot(nw, v) < 0.0) nw = -nw;
  vec2 l = treeLight(int(c.y) + id);
  float nl = dot(nw, uSunDir);
  vec3 amb = t.rgb * vec3(0.96, 1.06, 0.84) * (l.x * l.x * 2.546 * 2.3);   // 8/π; свет, прошедший сквозь соседние листья, трассировка не считала
  vec3 lit = nl > 0.0 ? vec3(nl) : vec3(0.78, 0.96, 0.44) * -nl;   // просвет на солнце желтее
  // мокрый глянец: блик солнца и бледное небо под скользящим углом
  vec3 h = normalize(v + uSunDir);
  float g = max(dot(nw, h), 0.0); g *= g; g *= g; g *= g; g *= g; g *= g;
  float k = 1.0 - max(dot(nw, v), 0.0); k *= k; k *= k;
  vec3 tone = mix(vec3(0.80, 0.84, 0.92), vec3(1.22, 1.14, 0.96), r.y) * (0.82 + 0.36 * r.z);
  vec3 e = (amb + uSunRad * lit * l.y) * tone;
  e += (uSunRad * (g * l.y * step(0.0, nl) * 0.9) + amb * (k * 0.8)) * 2.2;
  vLight = vec4(e, haze(w));
  vUv = s.xy;
  gl_Position = project(w);
}`;

export const LEAF_FRAG = /* glsl */ `
in highp vec2 vUv;
in mediump vec4 vLight;
uniform sampler2DArray uAtlas;
void main() {
  outColor = vec4(develop(mix(foliage(texture(uAtlas, vec3(vUv, 0.0)).rgb * vLight.rgb), uHaze, vLight.w)), 1.0);
}`;

export const WOOD_VERT = TREE_COMMON + /* glsl */ `
in vec3 position;
in vec2 aUv;
in uvec4 aInfo;                   // точка света (два байта), слой коры, затенение
out highp vec3 vUv;
out mediump vec4 vLight;
void main() {
  vec4 a = DRAW(0), q = DRAW(1), c = DRAW(3), t = DRAW(4);
  vec3 p = position;
  vec3 w = turn(q, p * a.w) + a.xyz;
  w.xz += vec2(sin(uTime * 1.3 + a.x + p.y * 0.7), cos(uTime * 1.1 + a.z + p.x * 0.6)) * t.w * 0.018 * p.y;
  vec2 l = treeLight(int(c.y) + int(aInfo.x) + int(aInfo.y) * 256);
  vLight = vec4((t.rgb * (l.x * l.x * 2.546) + uSunRad * l.y) * (float(aInfo.w) / 255.0) * 1.9, haze(w));
  vUv = vec3(aUv / 1024.0, float(aInfo.z));
  gl_Position = project(w);
}`;

export const WOOD_FRAG = /* glsl */ `
in highp vec3 vUv;
in mediump vec4 vLight;
uniform sampler2DArray uProps;
void main() { outColor = vec4(develop(mix(texture(uProps, vUv).rgb * vLight.rgb, uHaze, vLight.w)), 1.0); }`;
