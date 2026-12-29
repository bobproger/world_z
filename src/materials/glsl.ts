/** Общие куски шейдеров. Всё дорогое посчитано заранее, поэтому на пиксель приходится от одной до четырёх выборок. */

export const VERT = /* glsl */ `
precision highp float;
precision highp int;
precision highp sampler2D;
precision highp sampler2DArray;
uniform mat4 projectionMatrix;
uniform mat4 viewMatrix;
uniform sampler2D uDraw;
uniform vec3 uCam;
uniform float uHazeK;
uniform float uMirrorY;
uniform float uTime;
#ifndef GL_ANGLE_multi_draw
  #define gl_DrawID _gl_DrawID
  uniform int _gl_DrawID;
#endif
#define DRAW(k) texelFetch(uDraw, ivec2(k, gl_DrawID), 0)
vec4 project(vec3 w) {
#ifdef MIRROR
  // Отражение — это мир, перевёрнутый через плоскость воды. То, что ниже воды, прижимаем к ней.
  w.y = 2.0 * uMirrorY - max(w.y, uMirrorY);
#endif
  return projectionMatrix * (viewMatrix * vec4(w, 1.0));
}
float haze(vec3 w) { return 1.0 - exp(-distance(w, uCam) * uHazeK); }
vec3 turn(vec4 q, vec3 v) { return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v); }
`;

export const FRAG = /* glsl */ `
precision mediump float;
precision mediump sampler2DArray;
precision mediump sampler2D;
uniform float uExposure;
uniform vec3 uHaze;
out vec4 outColor;
// Кривая настоящей камеры, приближённая дробью от корня яркости: ошибка меньше 0,4 %, цена — девять умножений.
// Сканы листьев сняты под лампой и на солнце выходят ядовитыми. Снимки крон хранят исходный цвет, чтобы поправка не легла дважды.
vec3 foliage(vec3 c) {
#ifdef CAPTURE
  return c;
#else
  return mix(dot(c, vec3(0.2126, 0.7152, 0.0722)) * vec3(1.10, 1.0, 0.72), c, 0.70);
#endif
}
vec3 develop(vec3 c) {
#if defined(MIRROR) || defined(CAPTURE)
  return sqrt(min(c, 4.0) * 0.25);
#else
  vec3 t = sqrt(max(c, 0.0) * uExposure);
  return t * (10.71 * t - 0.224) / (t * (10.811 * t - 1.352) + 3.0616);
#endif
}
`;
