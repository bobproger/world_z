// Сжимает PNG в KTX2 (UASTC + Zstandard, на телефоне разворачивается в ASTC 4×4): encode.mjs <PNG> <выход> [процессов]
import { encodeToKTX2 } from 'ktx2-encoder';
import sharp from 'sharp';
import { fork } from 'node:child_process';
import { mkdirSync, readdirSync, statSync, existsSync, writeFileSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const [, , src, out, jobs = '4', list] = process.argv;
const srgb = (f) => /_c\.png$/.test(f);
const normal = (f) => /_n\.png$/.test(f);
// Без повтора кратных уровней: маски света и износа читаются один к одному.
async function one(f, half) {
  const dst = join(out, f.replace('.png', half ? '.half.ktx2' : '.ktx2'));
  const from = join(src, f);
  if (existsSync(dst) && statSync(dst).mtimeMs > statSync(from).mtimeMs) return;
  let im = sharp(readFileSync(from), { limitInputPixels: false });
  const { width, height } = await im.metadata();
  const d = half ? 2 : 1;
  const w = Math.max(4, Math.round(width / d / 4) * 4), h = Math.max(4, Math.round(height / d / 4) * 4);
  // fit: fill и отдельная альфа: премультипликация исказила бы высоту в канале A.
  const raw = await im.ensureAlpha().raw().toBuffer();
  let px = raw;
  if (w !== width || h !== height) {
    // Каналы разделяем сами: extractChannel в sharp выполняется уже после resize, и цвет успел бы умножиться на альфу.
    const ch = await Promise.all([0, 1, 2, 3].map((c) => {
      const one = Buffer.alloc(width * height);
      for (let i = 0; i < one.length; i++) one[i] = raw[i * 4 + c];
      return sharp(one, { raw: { width, height, channels: 1 }, limitInputPixels: false }).resize(w, h, { fit: 'fill', kernel: 'cubic' }).extractChannel(0).raw().toBuffer();
    }));
    px = Buffer.alloc(w * h * 4);
    for (let i = 0, n = w * h; i < n; i++) for (let c = 0; c < 4; c++) px[i * 4 + c] = ch[c][i];
  }
  const ktx = await encodeToKTX2(new Uint8Array(px), {
    isUASTC: true, needSupercompression: true, generateMipmap: true, enableDebug: false,
    isPerceptual: srgb(f), isSetKTX2SRGBTransferFunc: srgb(f), isNormalMap: normal(f), uastcLDRQualityLevel: 1,
    imageDecoder: async () => ({ width: w, height: h, data: new Uint8Array(px) }),
  });
  writeFileSync(dst, ktx);
}

if (list) {
  for (const t of JSON.parse(list)) {
    const t0 = Date.now();
    await one(t[0], t[1]);
    process.send?.(`${t[0]}${t[1] ? ' ½' : ''} ${((Date.now() - t0) / 1000).toFixed(1)} с`);
  }
  process.disconnect?.();
} else {
  mkdirSync(out, { recursive: true });
  const files = readdirSync(src).filter((f) => f.endsWith('.png'));
  const tasks = files.flatMap((f) => [[f, false], [f, true]]).map((t) => ({ t, w: statSync(join(src, t[0])).size / (t[1] ? 4 : 1) })).sort((a, b) => b.w - a.w);
  const n = +jobs, bins = Array.from({ length: n }, () => ({ w: 0, l: [] }));
  for (const { t, w } of tasks) { const b = bins.reduce((a, c) => (c.w < a.w ? c : a)); b.w += w; b.l.push(t); }
  let bad = 0;
  await Promise.all(bins.map((b) => new Promise((ok) => {
    const p = fork(process.argv[1], [src, out, '1', JSON.stringify(b.l)], { stdio: ['ignore', 'ignore', 'inherit', 'ipc'] });
    p.on('message', (m) => { if (process.env.VERBOSE) console.log(m); });
    p.on('exit', (c) => { if (c) bad++; ok(); });
  })));
  const all = readdirSync(out).filter((f) => f.endsWith('.ktx2')), sz = (k) => all.filter((f) => f.includes('.half.') === k).reduce((a, f) => a + statSync(join(out, f)).size, 0) / 1e6;
  console.log(`файлов ${all.length}, полные ${sz(false).toFixed(1)} МБ, половинные ${sz(true).toFixed(1)} МБ${bad ? `, упавших процессов ${bad}` : ''}`);
  process.exit(bad ? 1 : 0);
}
