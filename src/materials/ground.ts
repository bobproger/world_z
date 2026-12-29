/** Земля: готовый свет со страницы, плёнка воды с зеркальным отражением и солнечная дорожка. Мелкое зерно добавляется только у ног. */
export const GROUND_VERT = /* glsl */ `
in vec3 position;
in vec4 aInfo;                    // x — вид поверхности
out highp vec2 vUv;
flat out highp vec2 vLayer;
out mediump vec4 vView;           // к камере и дымка
#ifdef NEAR
out highp vec3 vFine;
out mediump float vClose;
#endif
void main() {
  vec4 a = DRAW(0);
  vec2 q = position.xz - a.xy;
  vUv = q * a.z * 0.984375 + 0.0078125;   // поле страницы — 8 точек из 1024
  vLayer = vec2(a.w, aInfo.x);
  vec3 v = uCam - position;
  vView = vec4(v, haze(position));
#ifdef NEAR
  vFine = vec3(q * 2.0, floor(aInfo.x + 0.5));
  vClose = clamp(1.25 - length(v) * 0.22, 0.0, 1.0);
#endif
  gl_Position = project(position);
}`;

export const GROUND_FRAG = /* glsl */ `
in highp vec2 vUv;
flat in highp vec2 vLayer;
in mediump vec4 vView;
#ifdef NEAR
in highp vec3 vFine;
in mediump float vClose;
uniform sampler2DArray uFine;
#endif
uniform sampler2DArray uPagesA;
uniform sampler2DArray uPagesB;
uniform float uGroundScale;
uniform sampler2D uReflect;
uniform highp vec2 uInvRes;
uniform vec4 uAxes;               // вправо и вперёд по земле
uniform vec3 uSunDir;
uniform vec3 uSunRad;
void main() {
  vec3 c = texture(uPagesA, vec3(vUv, vLayer.x)).rgb * uGroundScale;
  vec4 b = texture(uPagesB, vec3(vUv, vLayer.x));
  vec2 n = b.xy - 0.5;
  float film = b.z;
#ifdef NEAR
  vec4 d = texture(uFine, vFine);
  c *= 1.0 + (d.b * 2.0 - 1.0) * vClose;
  n += (d.xy - 0.5) * vClose * (1.0 - film * film) * 0.9;
#endif
  vec3 V = normalize(vView.xyz);
  float up = clamp(V.y + dot(n, V.xz), 0.02, 1.0);
  float f = 0.02 + 0.98 * exp2((-5.555 * up - 6.983) * up);
  // Зеркальная камера стоит под водой ровно под настоящей, поэтому отражение лежит в той же точке экрана.
  vec2 bend = vec2(dot(n, uAxes.xy), dot(n, uAxes.zw));
  vec3 r = textureLod(uReflect, gl_FragCoord.xy * uInvRes + bend * vec2(0.45, 0.8), (1.0 - film) * 5.0).rgb;
  r = r * r * 4.0;
  float k = film * f;
  c = c * (1.0 - k) + r * k;
  // Солнце в мокром зерне.
  float s = 2.0 * up * uSunDir.y - dot(V, uSunDir);   // отражённый взгляд против солнца при почти ровной земле
  s += 2.0 * dot(n, uSunDir.xz) * V.y;
  float g = 24.0 + film * film * 900.0;
  c += uSunRad * (min(g * 0.16 * exp2(g * (min(s, 1.0) - 1.0)), 4.0 + film * film * 50.0) * k * b.w);
  outColor = vec4(develop(mix(c, uHaze, vView.w)), 1.0);
}`;
