/**
 * Трава: настоящие травинки без текстур. Форма лежит в общем кусте 2×2 м (world/turf.ts), высота и густота — в карте газона,
 * а цвет, свет и тень берутся со страницы земли под корнем, поэтому граница между травой и снимком дёрна не видна.
 */
export const GRASS_VERT = /* glsl */ `
in vec2 aRoot;                      // место корня в кусте
in vec4 aDir;                       // куда клонится, наклон, рост
in vec4 aShape;                     // высота точки, край, ширина, тон
uniform sampler2DArray uPagesA;
uniform sampler2D uTurf;            // густота, рост
uniform highp sampler2D uHeight;    // высота газона
uniform float uGroundScale;
uniform vec3 uSkyLow;
uniform vec4 uWorld;                // угол мира и обратные размеры
uniform float uGrassReach;
out mediump vec4 vColor;
void main() {
  vec4 a = DRAW(0), b = DRAW(1);    // угол участка, поворот (косинус, синус) | плитка: угол, 1/сторона, слой
  vec2 r = aRoot - 0.5; mat2 m = mat2(a.z, a.w, -a.w, a.z);
  vec2 q = a.xy + 1.0 + m * r * 2.0, dir = m * aDir.xy;
  vec2 w01 = (q - uWorld.xy) * uWorld.zw;
  vec4 turf = textureLod(uTurf, w01, 0.0);
  float y0 = textureLod(uHeight, w01, 0.0).r;
  vec3 page = textureLod(uPagesA, vec3((q - b.xy) * b.z * 0.984375 + 0.0078125, b.w), 1.5).rgb * uGroundScale;
  float d = distance(vec3(q.x, y0, q.y), uCam), wide = aShape.z, t = aShape.x;
  float grow = step(aShape.w * 0.62 + 0.05, turf.r) * clamp((uGrassReach - d) * 0.25, 0.0, 1.0) * smoothstep(0.02, 0.35, turf.r);
  float H = (0.030 + 0.34 * turf.g) * (0.55 + 0.45 * aDir.w) * grow;
  H = mix(H, min(H, 0.075), step(0.5, wide));
  float W = (0.0016 + 0.0024 * fract(wide * 2.0) + 0.0030 * step(0.5, wide)) * (1.0 + max(d - 1.5, 0.0) * 0.55) * min(grow * 4.0, 1.0);
  float lean = 0.18 + 0.62 * (aDir.z * 0.5 + 0.5) + 0.5 * step(0.5, wide);
  float sway = (sin(uTime * 1.7 + q.x * 1.3 + q.y * 0.9) * 0.07 + sin(uTime * 4.3 + aShape.w * 40.0) * 0.02) * H * 4.0;
  vec3 w = vec3(q.x, y0 - 0.008, q.y);
  float side = (aShape.y - 0.5) * 2.0, bend = t * t * lean;
  w.xz += dir * ((bend + sway * t) * H) + vec2(-dir.y, dir.x) * (side * W * (1.0 - t * t * 0.6) * (wide > 0.5 ? 0.35 + 1.9 * t * (1.3 - t) : 1.0));
  w.y += H * t * (1.0 - 0.38 * lean * lean * t);
  float l = dot(page, vec3(0.30, 0.55, 0.15));
  // Свежая, обычная и сухая травинка; у корня темно, кончик просвечивает.
  vec3 tone = mix(vec3(0.62, 1.16, 0.28), vec3(0.98, 1.28, 0.40), smoothstep(0.1, 0.6, aShape.w));
  tone = mix(tone, vec3(1.50, 1.28, 0.74), smoothstep(0.86, 0.95, aShape.w));
  vec3 c = mix(page * vec3(1.1, 1.2, 0.9), tone * l, 0.75) * mix(0.42, 1.95, t * (1.35 - 0.35 * t));
  vColor = vec4(c + uSkyLow * (l * t * 0.10), haze(w));
  gl_Position = project(w);
}`;
export const GRASS_FRAG = /* glsl */ `
in mediump vec4 vColor;
void main() { outColor = vec4(develop(mix(vColor.rgb, uHaze, vColor.w)), 1.0); }`;
