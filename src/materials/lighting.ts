import { Matrix4, Vector2, Vector3, Vector4, type IUniform, type Texture, type Data3DTexture } from 'three';

/**
 * Общая модель света квартала.
 *  — Солнце: статическая карта глубины на весь квартал (рисуется один раз) + ближний динамический каскад.
 *  — Рассеянный свет: запечён в Cycles. Земля читает карту по мировым XZ, стены — атлас по uv1,
 *    всё остальное — объём проб. Поэтому динамические объекты совпадают по свету со статикой.
 */
export interface LightUniforms {
  [k: string]: IUniform;
  uSunMap: IUniform<Texture | null>;
  uSunMatrix: IUniform<Matrix4>;
  uSunParams: IUniform<Vector4>;     // texel, bias, нормальное смещение (м), радиус PCF
  uNear: IUniform<Vector4>;          // центр xz ближнего каскада, радиус, включён
  uGroundLight: IUniform<Texture | null>;
  uGroundRect: IUniform<Vector4>;    // x0, z0, 1/w, 1/h
  uWallLight: IUniform<Texture | null>;
  uProbe: IUniform<Data3DTexture | null>;
  uProbeMin: IUniform<Vector3>;
  uProbeInv: IUniform<Vector3>;
  uLightScale: IUniform<Vector4>;    // земля, стены, пробы, эталонная яркость открытого неба
  uSunDir: IUniform<Vector3>;
  uBlocks: IUniform<Vector4[]>;       // дома: центр xz, половины сторон
  uBlockDir: IUniform<Vector2[]>;     // направление длинной стороны
  uTime: IUniform<number>;
  uWind: IUniform<Vector4>;          // направление xz, сила, порывы
  uCam: IUniform<Vector3>;
  uRes: IUniform<Vector2>;
  uEdge: IUniform<Vector2>;          // край рисуемого круга: где начинает таять, где исчезает, м
  uPeak: IUniform<number>;           // предел яркости: ограничен только в проходе отражения
}

export function createLightUniforms(): LightUniforms {
  return {
    uSunMap: { value: null }, uSunMatrix: { value: new Matrix4() }, uSunParams: { value: new Vector4(1 / 4096, 0.0006, 0.04, 2.2) },
    uNear: { value: new Vector4(0, 0, 1, 0) },
    uGroundLight: { value: null }, uGroundRect: { value: new Vector4(0, 0, 1, 1) }, uWallLight: { value: null },
    uProbe: { value: null }, uProbeMin: { value: new Vector3() }, uProbeInv: { value: new Vector3(1, 1, 1) },
    uLightScale: { value: new Vector4(1, 1, 1, 1) }, uSunDir: { value: new Vector3(0, 1, 0) },
    uBlocks: { value: Array.from({ length: 6 }, () => new Vector4(1e4, 1e4, 1, 1)) }, uBlockDir: { value: Array.from({ length: 6 }, () => new Vector2(1, 0)) },
    uTime: { value: 0 }, uWind: { value: new Vector4(0.8, 0.6, 1, 0) }, uCam: { value: new Vector3() }, uRes: { value: new Vector2(1, 1) }, uEdge: { value: new Vector2(1e5, 2e5) }, uPeak: { value: 1e4 },
  };
}

/**
 * Край круга. Предмет у границы принимает цвет неба ровно за ним, поэтому исчезает без щелчка и без силуэта.
 * Ниже горизонта берётся цвет самого горизонта.
 */
export const EDGE_SKY = /* glsl */ `
      vec3 edgeDir = inverseTransformDirection( -normalize( vViewPosition ), viewMatrix );
      float edgeLow = 1.0 - smoothstep( -0.12, 0.02, edgeDir.y ); // ниже горизонта цвет размываем: иначе от облаков вниз тянутся полосы
      edgeDir.y = max( edgeDir.y, 0.02 );
      vec3 edgeSky = textureLod( envMap, envMapRotation * normalize( edgeDir ), 3.0 * edgeLow ).rgb * envMapIntensity;`;

export const LIGHT_PARS = /* glsl */ `
uniform highp sampler2DShadow uSunMap;
uniform mat4 uSunMatrix;
uniform vec4 uSunParams;
uniform vec4 uNear;
uniform vec4 uGroundRect;
uniform vec4 uLightScale;
uniform float uTime;
uniform vec2 uEdge;
uniform float uPeak;
varying vec3 vWPos;
#ifndef SUN_SOFT
#define SUN_SOFT 1.0
#endif

vec3 decodeLight(vec3 c) { return c * c; }

float pcfSun(vec2 uv, float z, float r) {
  float s = texture(uSunMap, vec3(uv, z)) * 2.0;
  s += texture(uSunMap, vec3(uv + vec2( 0.92, 0.38) * r, z));
  s += texture(uSunMap, vec3(uv + vec2(-0.38, 0.92) * r, z));
  s += texture(uSunMap, vec3(uv + vec2(-0.92,-0.38) * r, z));
  s += texture(uSunMap, vec3(uv + vec2( 0.38,-0.92) * r, z));
  #if SUN_TAPS > 5
  s += texture(uSunMap, vec3(uv + vec2( 0.42, 0.30) * r, z));
  s += texture(uSunMap, vec3(uv + vec2(-0.30, 0.42) * r, z));
  s += texture(uSunMap, vec3(uv + vec2(-0.42,-0.30) * r, z));
  s += texture(uSunMap, vec3(uv + vec2( 0.30,-0.42) * r, z));
  return s * 0.1;
  #else
  return s / 6.0;
  #endif
}

#ifdef LIT_GROUND
#define SUN_BIAS_K 0.12
#else
#define SUN_BIAS_K 1.0
#endif
float surfaceGloss = 1.0; // множитель отражения неба: у травы вдали его гасят сами стебли
float staticSun(vec3 p, vec3 n) {
  vec4 c = uSunMatrix * vec4(p + n * uSunParams.z * SUN_BIAS_K, 1.0);
  c.xyz /= c.w;
  if (any(lessThan(c.xy, vec2(0.001))) || any(greaterThan(c.xy, vec2(0.999))) || c.z > 1.0) return 1.0;
  return pcfSun(c.xy, c.z - uSunParams.y * SUN_BIAS_K, uSunParams.x * uSunParams.w * SUN_SOFT);
}

float sunShadow(vec3 p, vec3 n, float nearShadow) {
  float s = staticSun(p, n);
  if (uNear.w > 0.5) {
    float d = distance(p.xz, uNear.xy) / uNear.z;
    #ifdef FOLIAGE
      nearShadow = mix(nearShadow, s, 0.45); // в кроне резкая тень соседнего листа превращается в рябь
    #endif
    s = mix(nearShadow, s, smoothstep(0.72, 0.95, d));
  }
  return s;
}

#ifdef LIT_GROUND
uniform sampler2D uGroundLight;
#endif
#if defined(LIT_GROUND) || defined(SURROUND)
#ifndef OWN_SUN_DIR
uniform vec3 uSunDir;
#endif
uniform vec4 uBlocks[6];
uniform vec2 uBlockDir[6];
// Карта неба не знает про дома: без этой проверки мокрый асфальт в тени фасада отражал бы белое небо сквозь стену.
// xyz — нормаль фасада, в который ушёл отражённый луч, w — насколько он закрывает небо.
vec4 blockedBy(vec3 p, vec3 d, float rough) {
  vec4 hit = vec4(0.0, 0.0, 0.0, 0.0);
  for (int i = 0; i < 6; i++) {
    vec4 b = uBlocks[i]; vec2 u = uBlockDir[i], v = vec2(-u.y, u.x), q = p.xz - b.xy;
    vec2 o = vec2(dot(q, u), dot(q, v)), e = vec2(dot(d.xz, u), dot(d.xz, v));
    e += vec2(1e-4) * (step(vec2(0.0), e) * 2.0 - 1.0);
    vec2 a = (-b.zw - o) / e, c = (b.zw - o) / e, lo = min(a, c), hi = max(a, c);
    float t = max(lo.x, lo.y);
    if (min(hi.x, hi.y) < t || t < 0.0) continue;
    float soft = 0.5 + t * (0.05 + rough * 0.7), k = 1.0 - smoothstep(-soft, soft, p.y + d.y * t - 14.6);
    k *= smoothstep(0.0, 0.1 + rough * 14.0, min(hi.x, hi.y) - t); // угол дома в шершавом отражении размыт
    vec2 n = lo.x > lo.y ? -sign(e.x) * u : -sign(e.y) * v;
    if (k > hit.w) hit = vec4(n.x, 0.0, n.y, k);
  }
  return hit;
}
#endif
#ifdef SURROUND
float vnoise(vec2 p); // тело — в шейдере материала
// Что видит в отражении лак, хром или стекло: внизу мокрый асфальт с пятнами солнца, у горизонта дома и кроны, выше небо.
vec3 surroundings(vec3 p, vec3 d, float rough, vec3 sky, vec3 sun) {
  float flat1 = max(length(d.xz), 0.05), soft = 0.04 + rough * 1.1;
  vec2 dir = d.xz / flat1;
  vec4 wall = blockedBy(p, d, rough);
  vec2 w = vec2(dot(p.xz + dir * 20.0, vec2(-wall.z, wall.x)), p.y + d.y / flat1 * 20.0);
  float win = step(0.55, fract(w.x / 2.9)) * step(0.45, fract(w.y / 2.8)) * (1.0 - smoothstep(0.08, 0.3, rough)); // ряды окон на доме напротив
  vec3 wallRad = vec3(0.42, 0.38, 0.32) * 0.318 * (vec3(0.40, 0.45, 0.58) * uLightScale.w + sun * max(0.0, dot(wall.xyz, uSunDir)) * 0.45) * (1.0 - 0.38 * win);
  vec3 rad = mix(sky, wallRad, wall.w);
  vec2 at = p.xz + dir * 14.0; float ry = p.y + d.y / flat1 * 14.0;
  float top = 1.5 + 10.0 * smoothstep(0.15, 0.75, vnoise(at * 0.17)) + 2.0 * vnoise(at * 0.9 + ry * 0.4) + 1.1 * vnoise(at * 3.1 + ry * 1.3);
  float k = (1.0 - smoothstep(top - soft * 9.0, top + soft * 9.0, ry)) * 0.94;
  rad = mix(rad, vec3(0.056, 0.070, 0.031) * uLightScale.w * (0.35 + 1.3 * vnoise(at * 1.7 + ry * 1.5)), k);
  float t = max(p.y, 0.05) / max(-d.y, 0.02); vec2 g = p.xz + d.xz * t;
  float reach = length(d.xz) * t; // под самим кузовом темно
  vec3 ground = vec3(0.105, 0.100, 0.092) * 0.318 * (uLightScale.w * 0.55 + sun * 0.45 * smoothstep(0.42, 0.62, vnoise(g * 0.8))) * smoothstep(0.0, 1.1, reach);
  return mix(ground, rad, smoothstep(-soft, soft, d.y + 0.01));
}
#endif
#ifdef LIT_GROUND
vec3 bakedIrradiance(vec3 p, vec3 n) {
  return decodeLight(texture2D(uGroundLight, (p.xz - uGroundRect.xy) * uGroundRect.zw).rgb) * uLightScale.x;
}
#elif defined(LIT_WALL)
uniform sampler2D uWallLight;
varying vec2 vWallUv;
vec3 bakedIrradiance(vec3 p, vec3 n) { return decodeLight(texture2D(uWallLight, vWallUv).rgb) * uLightScale.y; }
#else
uniform highp sampler3D uProbe;
uniform vec3 uProbeMin;
uniform vec3 uProbeInv;
// Две половины объёма по высоте: свет сверху и свет снизу (отражённый от земли).
vec3 bakedIrradiance(vec3 p, vec3 n) {
  vec3 q = clamp((p + n * 0.35 - uProbeMin) * uProbeInv, vec3(0.002), vec3(0.998));
  float hy = clamp(q.y * 0.5, 0.004, 0.496);
  vec3 up = decodeLight(texture(uProbe, vec3(q.x, hy, q.z)).rgb);
  vec3 dn = decodeLight(texture(uProbe, vec3(q.x, hy + 0.5, q.z)).rgb);
  float t = n.y * 0.5 + 0.5;
  return mix(dn, up, t * t * (3.0 - 2.0 * t)) * uLightScale.z;
}
#endif
`;

/** Замены в кусках шейдера three.js. Каждая проверяется: смена версии не должна тихо сломать свет. */
export function patchLighting(fragment: string, chunk: (name: string) => string): string {
  let begin = chunk('lights_fragment_begin');
  begin = must(begin,
    'getDirectionalLightInfo( directionalLight, directLight );',
    'getDirectionalLightInfo( directionalLight, directLight );\n\t\tfloat nearSun = 1.0;');
  begin = must(begin,
    /directLight\.color \*= \( directLight\.visible && receiveShadow \) \? (getShadow\( directionalShadowMap\[ i \][^;]*?\]\s*\)) : 1\.0;/,
    'if ( uNear.w > 0.5 && receiveShadow ) nearSun = $1;');
  begin = must(begin, 'directionalLightShadow.shadowBias', '( directionalLightShadow.shadowBias * SUN_BIAS_K )');
  const loop = begin.lastIndexOf('RE_Direct( directLight, geometryPosition, geometryNormal', begin.indexOf('NUM_RECT_AREA_LIGHTS'));
  begin = begin.slice(0, loop) + /* glsl */ `
    vec3 worldN = inverseTransformDirection( geometryNormal, viewMatrix );
    vec3 geoN = inverseTransformDirection( nonPerturbedNormal, viewMatrix );
    float sunVis = sunShadow( vWPos, geoN, nearSun ) * surfaceSunOcclusion;
    directLight.color *= sunVis;
    #ifdef FOLIAGE
      // Лист тонкий: если солнце с нашей стороны, видно отражённый свет, если с обратной — просвет.
      vec3 faceN = normalize( cross( dFdx( vViewPosition ), dFdy( vViewPosition ) ) );
      // Вдали карточка — это десятки листьев в разные стороны: светим её как часть кроны, иначе она читается одним огромным листом.
      float mass = smoothstep( 1.2, 3.2, leafLod );
      vec3 leafN = normalize( mix( faceN, nonPerturbedNormal * 1.6 + faceN * 0.3, mass ) + ( geometryNormal - nonPerturbedNormal ) * mix( 1.2, 2.2, mass ) );
      float side = dot( leafN, directLight.direction );
      float glow = pow( saturate( dot( -geometryViewDir, directLight.direction ) ), 4.0 );
      float crown = mix( 0.42, 1.0, smoothstep( -0.35, 0.75, dot( nonPerturbedNormal, directLight.direction ) ) );
      directLight.color *= crown;
      reflectedLight.directDiffuse += directLight.color * leafTransmission * ( saturate( -side * 0.85 + 0.15 ) + glow * 0.45 ) * RECIPROCAL_PI;
      vec3 bentN = geometryNormal;
      geometryNormal = normalize( leafN + bentN * 0.35 );
    #endif
    ` + begin.slice(loop);

  // Рассеянный свет дальше считается уже по нормали кроны, а не отдельной карточки.
  const call = begin.indexOf(';', begin.indexOf('RE_Direct( directLight', begin.indexOf('sunVis'))) + 1;
  begin = begin.slice(0, call) + '\n    reflectedLight.directSpecular *= surfaceGloss;' + begin.slice(call);
  begin = begin.slice(0, call) + '\n    #ifdef FOLIAGE\n      geometryNormal = bentN; reflectedLight.directSpecular *= mix( 0.28, 0.05, smoothstep( 0.15, 0.8, dot( -geometryViewDir, directLight.direction ) ) ); // против солнца блик выбеливал бы всю крону\n    #endif' + begin.slice(call);

  let maps = chunk('lights_fragment_maps');
  maps = must(maps, 'irradiance += getIBLIrradiance( geometryNormal );', /* glsl */ `
      vec3 bakedE = bakedIrradiance( vWPos, inverseTransformDirection( geometryNormal, viewMatrix ) );
      #ifdef INDOOR
        if ( vBase < 0.5 ) bakedE = vec3( 0.20, 0.21, 0.23 ) * uLightScale.w; // именно условие: внутри стен сетка проб даёт 0/0, и смешивание оставило бы черноту
      #endif
      irradiance += bakedE * surfaceAO;
      #ifdef FOLIAGE
        // Свет с обратной стороны проходит сквозь лист и выходит жёлто-зелёным.
        reflectedLight.indirectDiffuse += bakedIrradiance( vWPos, -inverseTransformDirection( geometryNormal, viewMatrix ) ) * leafTransmission * surfaceAO * 0.42 * RECIPROCAL_PI;
      #endif`);
  // Затенённые места не должны отражать открытое небо: отражение гасится по запечённому свету.
  maps = must(maps, 'radiance += iblRadiance;', /* glsl */ `
      float openness = saturate( luminance( bakedE ) / uLightScale.w * 1.35 );
      #ifdef SURROUND
        iblRadiance = surroundings( vWPos, inverseTransformDirection( reflect( -geometryViewDir, geometryNormal ), viewMatrix ), material.roughness, iblRadiance * mix( openness, 1.0, 0.55 ), directionalLights[ 0 ].color );
        openness = 1.0;
      #endif
      iblRadiance *= mix( openness, 1.0, specularOpen ) * mix( surfaceAO, 1.0, 0.35 ) * surfaceGloss;
      #ifdef LIT_GROUND
        vec4 wallHit = blockedBy( vWPos, inverseTransformDirection( reflect( -geometryViewDir, geometryNormal ), viewMatrix ), material.roughness );
        vec3 wallRad = vec3( 0.42, 0.38, 0.32 ) * RECIPROCAL_PI * ( vec3( 0.40, 0.45, 0.58 ) * uLightScale.w + directionalLights[ 0 ].color * max( 0.0, dot( wallHit.xyz, uSunDir ) ) * 0.45 );
        iblRadiance = mix( iblRadiance, wallRad * surfaceGloss, wallHit.w );
        // Над двором почти везде стоят кроны: у горизонта мокрый асфальт видит их, а не белое небо.
        vec3 rd = inverseTransformDirection( reflect( -geometryViewDir, geometryNormal ), viewMatrix );
        float flat1 = max( length( rd.xz ), 0.05 ), ry = rd.y / flat1 * 15.0;
        vec2 at = vWPos.xz + rd.xz / flat1 * 15.0;
        float crownTop = 1.5 + 11.0 * smoothstep( 0.15, 0.75, vnoise( at * 0.17 ) ) + 2.2 * vnoise( at * 0.9 + ry * 0.4 ) + 1.2 * vnoise( at * 3.7 + ry * 1.3 );
        float crownSoft = 0.15 + material.roughness * 9.0;
        float crownK = ( 1.0 - smoothstep( crownTop - crownSoft, crownTop + crownSoft, ry ) ) * mix( 0.96, 0.62, smoothstep( 0.05, 0.4, material.roughness ) );
        vec3 crownRad = vec3( 0.056, 0.070, 0.031 ) * uLightScale.w * ( 0.35 + 1.3 * vnoise( at * 2.3 + ry * 1.9 ) );
        iblRadiance = mix( iblRadiance, crownRad * surfaceGloss, crownK );
      #endif
      #ifdef FOLIAGE
        iblRadiance *= 0.22; // восковой блеск неба делал кроны серыми
      #endif
      radiance += iblRadiance;`);
  // Воздух после дождя влажный: даль светлеет и чуть голубеет, в сторону солнца — теплеет.
  fragment = must(fragment, '#include <opaque_fragment>', /* glsl */ `
    #if NUM_DIR_LIGHTS > 0
    {
      float airK = 1.0 - exp( -length( vViewPosition ) * 0.0006 );
      float toSun = saturate( dot( -normalize( vViewPosition ), directionalLights[ 0 ].direction ) );
      outgoingLight = mix( outgoingLight, vec3( 0.42, 0.47, 0.54 ) + vec3( 0.62, 0.48, 0.32 ) * pow( toSun, 5.0 ), airK );
    }
    #endif
    #ifdef USE_ENVMAP
    float edgeK = smoothstep( uEdge.x, uEdge.y, length( vViewPosition ) );
    if ( edgeK > 0.0 ) {${EDGE_SKY}
      outgoingLight = mix( outgoingLight, edgeSky, edgeK );
    }
    #endif
    outgoingLight = min( outgoingLight, vec3( uPeak ) );
    #include <opaque_fragment>`);
  fragment = must(fragment, '#include <lights_fragment_begin>', begin);
  return must(fragment, '#include <lights_fragment_maps>', maps);
}

export function must(src: string, find: string | RegExp, to: string): string {
  const out = src.replace(find, to);
  if (out === src) throw new Error(`Шейдер three.js изменился: не найден фрагмент ${String(find).slice(0, 80)}`);
  return out;
}
