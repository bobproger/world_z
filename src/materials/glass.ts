/** Стекло непрозрачное: за ним снимок комнаты с глубиной, поверх — отражение двора. Наложения слоёв нет. */
export const GLASS_VERT = /* glsl */ `
in vec3 position;
in vec4 aNormal;
in vec4 aWin;                     // место на окне 0…1 и размер окна в метрах
in vec4 aRoom;                    // комната, грязь, карта окружения, свет в комнате
out highp vec3 vUv;
out mediump vec4 vView;           // сдвиг взгляда вглубь, доля отражения, дымка
out mediump vec3 vRefl;
flat out mediump vec4 vRoom;
void main() {
  vec3 n = normalize(aNormal.xyz), v = normalize(uCam - position), t = normalize(vec3(n.z, 0.0, -n.x) + vec3(1e-4, 0.0, 0.0)), b = cross(n, t);
  float c = max(dot(n, v), 0.03), k = 1.0 - c, f = k * k; f = 0.055 + 0.945 * f * f * k;
  vUv = vec3(aWin.xy, aRoom.x);
  vView = vec4(vec2(-dot(v, t), dot(v, b)) / max(c, 0.25) / aWin.zw, f, haze(position));
  vRefl = reflect(-v, n);
  vRoom = aRoom;
  gl_Position = project(position);
}`;

export const GLASS_FRAG = /* glsl */ `
in highp vec3 vUv;
in mediump vec4 vView;
in mediump vec3 vRefl;
flat in mediump vec4 vRoom;
uniform sampler2DArray uRooms;
uniform sampler2DArray uEnv;
void main() {
  // Альфа снимка — глубина: занавеска почти не движется, стена комнаты уходит за раму.
  vec2 p = vUv.xy * 0.5 + 0.25;
  float d = texture(uRooms, vec3(p, vUv.z)).a;
  p = clamp(p + vView.xy * (d * 0.5), 0.01, 0.99);
  vec3 c = texture(uRooms, vec3(p, vUv.z)).rgb; c *= vRoom.w;
  vec3 r = vRefl / (abs(vRefl.x) + abs(vRefl.y) + abs(vRefl.z));
  vec2 q = r.y < 0.0 ? (1.0 - abs(r.zx)) * vec2(r.x < 0.0 ? -1.0 : 1.0, r.z < 0.0 ? -1.0 : 1.0) : r.xz;
  vec3 env = texture(uEnv, vec3(q * 0.492 + 0.5, vRoom.z)).rgb;
  env *= env * 6.0;
  c = c * (1.0 - vView.z) * 0.86 + env * vView.z * 1.35 + env * (vRoom.y * 0.05);
  outColor = vec4(develop(mix(c, uHaze, vView.w)), 1.0);
}`;
