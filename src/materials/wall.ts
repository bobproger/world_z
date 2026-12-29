/** Стены: весь свет, краска, трещины и потёки уже на странице. */
export const WALL_VERT = /* glsl */ `
in vec3 position;
in vec2 uv;
out highp vec2 vUv;
flat out highp float vLayer;
out mediump vec2 vMix;            // дымка и близость
#ifdef NEAR
out highp vec2 vFine;
#endif
void main() {
  vec4 a = DRAW(0);
  vUv = uv; vLayer = a.x;
  vMix = vec2(haze(position), clamp(1.3 - distance(position, uCam) * 0.26, 0.0, 1.0));
#ifdef NEAR
  vFine = uv * a.y;               // сторона страницы в плитках мелкого зерна
#endif
  gl_Position = project(position);
}`;

export const WALL_FRAG = /* glsl */ `
in highp vec2 vUv;
flat in highp float vLayer;
in mediump vec2 vMix;
#ifdef NEAR
in highp vec2 vFine;
uniform sampler2DArray uFine;
#endif
uniform sampler2DArray uPagesA;
uniform float uWallScale;
void main() {
  vec3 c = texture(uPagesA, vec3(vUv, vLayer)).rgb * uWallScale;
#ifdef NEAR
  c *= 1.0 + (texture(uFine, vec3(vFine, 3.0)).b * 2.0 - 1.0) * vMix.y;
#endif
  outColor = vec4(develop(mix(c, uHaze, vMix.x)), 1.0);
}`;
