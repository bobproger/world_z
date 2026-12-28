import { CustomToneMapping, PCFShadowMap, ShaderChunk, SRGBColorSpace, WebGLRenderer } from 'three';
import type { QualityProfile } from '../perf/Quality';

export class UnsupportedError extends Error { override name = 'UnsupportedError'; }

// AgX сам по себе плоский: это заготовка под «проявку». Добавляем её здесь — контраст, насыщенность, лёгкое тепло в светах.
const LOOK = /* glsl */ `
vec3 CustomToneMapping( vec3 color ) {
  color = AgXToneMapping( color );
  vec3 v = pow( max( color, vec3( 0.0 ) ), vec3( 0.80 ) );       // к воспринимаемой шкале
  v = mix( v, v * v * ( 3.0 - 2.0 * v ), 0.24 );
  float l = dot( v, vec3( 0.2126, 0.7152, 0.0722 ) );
  v = max( vec3( 0.0 ), mix( vec3( l ), v, 1.14 ) );
  v *= mix( vec3( 0.985, 1.0, 1.02 ), vec3( 1.015, 1.0, 0.975 ), smoothstep( 0.15, 0.85, l ) );
  // «Проявка» по гистограмме настоящего снимка: чёрная точка на месте теней под кустами, света не выбиваются.
  v = pow( v, vec3( 0.568 ) );
  v = pow( max( ( v - 0.040 ) / 0.960, vec3( 0.0 ) ), vec3( 0.97 ) );
  v = mix( v, v * v * ( 3.0 - 2.0 * v ), 0.30 );
  return saturate( pow( v, vec3( 2.2 ) ) );
}`;
if (!ShaderChunk.tonemapping_pars_fragment.includes('AgXToneMapping( color )')) {
  const stock = 'vec3 CustomToneMapping( vec3 color ) { return color; }';
  if (!ShaderChunk.tonemapping_pars_fragment.includes(stock)) throw new Error('Шейдер three.js изменился: нет места для тональной кривой');
  ShaderChunk.tonemapping_pars_fragment = ShaderChunk.tonemapping_pars_fragment.replace(stock, LOOK);
}

// Один NaN-пиксель в карте отражения расползается по mip-уровням чёрным пятном, поэтому каждый материал отдаёт только конечный цвет.
if (!ShaderChunk.opaque_fragment.includes('1.0e4')) ShaderChunk.opaque_fragment += /* glsl */ `
gl_FragColor.rgb = dot( gl_FragColor.rgb, vec3( 1.0 ) ) < 1.0e4 ? max( gl_FragColor.rgb, vec3( 0.0 ) ) : vec3( 0.0 );
`;

// Штатный PCF крутит отсчёты шумом по экрану — в полутени от листвы виден «плетёный» узор. Угол делаем постоянным: край мягкий и чистый.
{
  const noise = 'interleavedGradientNoise( gl_FragCoord.xy )';
  if (ShaderChunk.shadowmap_pars_fragment.includes(noise)) ShaderChunk.shadowmap_pars_fragment = ShaderChunk.shadowmap_pars_fragment.replaceAll(noise, '0.13');
  else console.warn('Шейдер three.js изменился: шум PCF не найден');
}

/** WebGL 2 — базовый и обязательный режим: его поддерживает Android WebView. */
export class RenderHost {
  readonly gl: WebGLRenderer;
  scale = 1;
  onLost: (() => void) | null = null;
  onRestored: (() => void) | null = null;
  onResize: ((w: number, h: number) => void) | null = null;
  private cap = 1;

  constructor(private host: HTMLElement) {
    const canvas = document.createElement('canvas');
    const opts: WebGLContextAttributes = { antialias: true, alpha: false, depth: true, stencil: false, powerPreference: 'high-performance' };
    const ctx = canvas.getContext('webgl2', opts);
    if (!ctx) throw new UnsupportedError('WebGL 2 недоступен');
    this.gl = new WebGLRenderer({ canvas, context: ctx, antialias: true, powerPreference: 'high-performance' });
    this.gl.outputColorSpace = SRGBColorSpace;
    this.gl.toneMapping = CustomToneMapping;
    this.gl.shadowMap.enabled = true;
    this.gl.shadowMap.type = PCFShadowMap;
    this.gl.info.autoReset = false; // считаем все проходы кадра вместе
    host.append(canvas);
    canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); this.onLost?.(); });
    canvas.addEventListener('webglcontextrestored', () => this.onRestored?.());
    new ResizeObserver(() => this.apply()).observe(host);
  }

  setQuality(q: QualityProfile): void { this.cap = q.maxPixelRatio; this.apply(); }
  setScale(s: number): void { this.scale = s; this.apply(); }

  apply(): void {
    const w = Math.max(1, this.host.clientWidth), h = Math.max(1, this.host.clientHeight);
    const native = devicePixelRatio || 1;
    this.gl.setPixelRatio(Math.min(native, Math.min(native, this.cap) * this.scale)); // чётче родного экрана рисовать незачем
    this.gl.setSize(w, h, false);
    this.onResize?.(w, h);
  }
}
