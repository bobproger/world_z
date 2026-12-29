/**
 * Опавшие листья и окурки у ног. Лист лежит ровно на своём снимке, вписанном в страницу земли, поэтому граница десяти метров не видна:
 * там он просто сжимается, а под ним остаётся нарисованный. Форма — сетка 3×4 точки: края загнуты, верхушка приподнята, у каждого по-своему.
 */
export const LITTER_VERT = /* glsl */ `
uniform highp sampler2D uLitter;  // по три ячейки на лист: место и размер | поворот, снимок, развороты | свет неба и солнце
uniform vec4 uLitterGrid;         // столбцов, шаг, сторона, дальность
uniform vec3 uSunDir;
uniform vec3 uSunRad;
out highp vec2 vUv;
out mediump vec4 vLight;
void main() {
  int i = int(DRAW(0).x + 0.5) + gl_VertexID / 12, k = gl_VertexID % 12, at = i * 3;
  #define CELL(o) texelFetch(uLitter, ivec2((at + o) % 1536, (at + o) / 1536), 0)
  vec4 a = CELL(0), b = CELL(1), c = CELL(2);
  float u = float(k % 3) * 0.5, v = float(k / 3) / 3.0, s = abs(a.w), shot = floor(b.y);
  bool flat_ = shot > uLitterGrid.x * 6.5 - 1.0 || b.y - shot > 0.25; // окурок и лист на воде не топорщатся
  float d = distance(a.xyz, uCam); s *= clamp((uLitterGrid.w - d) * 0.5, 0.0, 1.0);
  float fold = flat_ ? 0.0 : 0.10 + 0.30 * abs(b.z), curl = flat_ ? 0.0 : 0.06 + 0.42 * abs(b.w), x = (u - 0.5) * 2.0;
  vec2 up = vec2(sin(b.x), -cos(b.x)), right = vec2(cos(b.x), sin(b.x)) * (a.w < 0.0 ? -1.0 : 1.0);
  vec3 w = a.xyz; w.xz += right * (x * 0.5 * s * cos(b.z)) + up * (v * s * cos(b.w));
  w.y += s * (x * x * fold * 0.5 + v * v * curl * 0.6) + 0.001;
  vec3 n = normalize(vec3(-right.x * x * fold - up.x * v * curl, 0.8, -right.y * x * fold - up.y * v * curl));
  float nl = dot(n, uSunDir);
  vLight = vec4(c.rgb * (0.65 + 0.35 * n.y) / 3.14159 + uSunRad * (c.a * (max(nl, 0.0) + 0.35 * max(-nl, 0.0))), haze(w));
  vUv = vec2((mod(shot, uLitterGrid.x) * uLitterGrid.y + 2.0 + u * uLitterGrid.z) / 1024.0, (floor(shot / uLitterGrid.x + 0.01) * uLitterGrid.y + 2.0 + (1.0 - v) * uLitterGrid.z) / 2048.0);
  gl_Position = project(w);
}`;
export const LITTER_FRAG = /* glsl */ `
in highp vec2 vUv;
in mediump vec4 vLight;
uniform sampler2DArray uLitterTex;
void main() {
  vec4 t = texture(uLitterTex, vec3(vUv, 0.0));
  if (t.a < 0.45) discard;
  outColor = vec4(develop(mix(t.rgb * vLight.rgb, uHaze, vLight.w)), 1.0);
}`;
