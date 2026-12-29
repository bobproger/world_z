/** Предметы и машины: один слой скана, цвет и готовый свет — из вершин. Отражение неба считается в точке: на большой гладкой двери интерполяция между вершинами рисовала треугольники. У машин — из карты окружения. */
export const PROP_VERT = /* glsl */ `
in vec4 aPos;                     // координаты куска и номер слоя
in vec4 aNormal;                  // октаэдр, блеск, видимость солнца
in vec2 aUv;
in vec4 aTint;
in vec4 aLight;
uniform vec3 uSunDir;
out highp vec3 vUv;
out mediump vec4 vTint;           // краска и дымка
out mediump vec3 vLight;
#ifdef CAR
out mediump vec3 vRefl;
out mediump vec2 vCoat;           // отражение лака и карта окружения
out highp vec3 vSun;              // место на карте теней и наклон к солнцу
#else
out mediump vec3 vN;
out highp vec3 vV;
out mediump vec3 vGloss;          // открытость небу, блеск, видимость солнца
#endif
void main() {
  vec4 a = DRAW(0);
  vec3 w = aPos.xyz / 3000.0 + a.xyz;
  vec3 n = vec3(aNormal.xy, 1.0 - abs(aNormal.x) - abs(aNormal.y));
  if (n.z < 0.0) n.xy = (1.0 - abs(n.yx)) * vec2(n.x < 0.0 ? -1.0 : 1.0, n.y < 0.0 ? -1.0 : 1.0);
  n = normalize(n);
  vec3 e = aLight.rgb * aLight.rgb * aLight.rgb * 4.0;
  vUv = vec3(aUv / 2048.0, aPos.w);
  vTint = vec4(aTint.rgb * aTint.rgb * 2.0, haze(w));
  vLight = e;
#ifdef CAR
  vec3 v = normalize(uCam - w);
  float k = 1.0 - clamp(dot(n, v), 0.0, 1.0), f = k * k; f = 0.04 + 0.96 * f * f * k;
  vRefl = reflect(-v, n);
  vCoat = vec2(f * aTint.a, a.w);
  vec4 b = DRAW(1);                                                // середина машины
  vec3 su = normalize(cross(vec3(0.0, 1.0, 0.0), uSunDir)), sv = cross(uSunDir, su);
  vSun = vec3(vec2(dot(w - b.xyz, su), dot(w - b.xyz, sv)) / b.w + 0.5, aNormal.w);
#else
  vN = n; vV = uCam - w;
  vGloss = vec3(min(dot(e, vec3(0.6)), 1.0), aNormal.z, aNormal.w); // чем темнее место, тем меньше неба оно отражает
#endif
  gl_Position = project(w);
}`;

export const PROP_FRAG = /* glsl */ `
in highp vec3 vUv;
in mediump vec4 vTint;
in mediump vec3 vLight;
uniform sampler2DArray uProps;
#ifdef CAR
in mediump vec3 vRefl;
in mediump vec2 vCoat;
in highp vec3 vSun;
uniform vec3 uSunRad;
uniform highp vec3 uSunDir;
uniform sampler2DArray uEnv;
#else
in mediump vec3 vN;
in highp vec3 vV;
in mediump vec3 vGloss;
uniform vec3 uSunRad;
uniform highp vec3 uSunDir;
uniform vec3 uSkyLow;
uniform vec3 uSkyHigh;
#endif
void main() {
  vec4 t = texture(uProps, vUv);
#ifdef CAR
  float lit = texture(uEnv, vec3(vSun.xy, vCoat.y)).a;                    // тени деревьев и домов на этой машине
  vec3 c = t.rgb * vTint.rgb * (vLight + uSunRad * (vSun.z * lit));
  float g = max(dot(normalize(vRefl), uSunDir), 0.0); g *= g; g *= g; g *= g; g *= g; g *= g; g *= g;   // 64-я степень: блик солнца на лаке
  c += uSunRad * (g * (0.4 + 5.0 * g * g) * lit * vCoat.x * t.a);
  vec3 r = vRefl / (abs(vRefl.x) + abs(vRefl.y) + abs(vRefl.z));
  vec2 q = r.y < 0.0 ? (1.0 - abs(r.zx)) * vec2(r.x < 0.0 ? -1.0 : 1.0, r.z < 0.0 ? -1.0 : 1.0) : r.xz;
  vec3 env = textureLod(uEnv, vec3(q * 0.492 + 0.5, vCoat.y), (1.0 - t.a) * 5.0).rgb;
  c += env * env * 6.0 * vCoat.x * t.a;
#else
  vec3 c = t.rgb * mix(vec3(1.0), vTint.rgb, t.a) * vLight, n = normalize(vN), v = normalize(vV);
  float nv = max(dot(n, v), 0.0), k = 1.0 - nv, f = k * k; f = 0.04 + 0.96 * f * f * k;
  float s = max(2.0 * nv * dot(n, uSunDir) - dot(v, uSunDir), 0.0); s *= s; s *= s; s *= s; s *= s; s *= s;
  c += (mix(uSkyLow, uSkyHigh, smoothstep(-0.15, 0.45, 2.0 * nv * n.y - v.y)) * (vGloss.x * f) + uSunRad * (s * f * 3.0 * vGloss.z)) * vGloss.y;
#endif
  outColor = vec4(develop(mix(c, uHaze, vTint.w)), 1.0);
}`;
