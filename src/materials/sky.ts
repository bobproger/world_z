export const SKY_VERT = /* glsl */ `
in vec3 position;
in vec2 uv;
out highp vec2 vUv;
void main() {
  vUv = uv;
  vec3 w = position * 300.0;
#ifdef MIRROR
  w.y = -w.y;                     // камера осталась на месте, перевёрнут мир: небо уходит под горизонт
#endif
  vec4 p = projectionMatrix * vec4(mat3(viewMatrix) * w, 1.0);
  gl_Position = p.xyww;           // всегда позади всего, поэтому рисуется только там, где пусто
}`;
export const SKY_FRAG = /* glsl */ `
in highp vec2 vUv;
uniform sampler2DArray uSky;
uniform float uSkyScale;
void main() { outColor = vec4(develop(texture(uSky, vec3(vUv, 0.0)).rgb * uSkyScale), 1.0); }`;

export const WIRE_VERT = /* glsl */ `
in vec3 position;
in vec3 normal;
uniform highp vec2 uInvRes;
out mediump float vA;
void main() {
  vec4 a = projectionMatrix * (viewMatrix * vec4(position, 1.0)), b = projectionMatrix * (viewMatrix * vec4(position + normal * 0.02, 1.0));
  vec2 d = b.xy / b.w - a.xy / a.w; float l = length(d / uInvRes) + 1e-4, r = 0.009 * 50.0 * l * 0.5;
  vA = min(1.0, r / 0.75);        // провод тоньше точки экрана: рисуем шириной в точку, но бледнее — не рвётся и не мерцает
  a.xy += normalize(d) * max(r, 0.75) * uInvRes * 2.0 * a.w;
  gl_Position = a;
}`;
export const WIRE_FRAG = /* glsl */ `
in mediump float vA;
void main() { outColor = vec4(0.035, 0.035, 0.04, vA * 0.85); }`;
