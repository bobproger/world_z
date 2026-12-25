// Официальные анимации подарков Telegram (.tgs) -> прозрачные картинки webp.
// node tools/gifts/render.mjs <папка с .tgs> <куда сохранить> [размер]
import { createRequire } from 'node:module';
import { mkdir, readFile, readdir, stat, writeFile } from 'node:fs/promises';
import { basename, join } from 'node:path';
import { gunzipSync } from 'node:zlib';

const { chromium } = createRequire(import.meta.url)('playwright');
const [from, to, size = '288'] = process.argv.slice(2);
await mkdir(to, { recursive: true });
const done = new Set((await readdir(to)).map((f) => basename(f, '.webp')));
const queue = [];
for (const f of await readdir(from)) if (f.endsWith('.tgs') && !done.has(basename(f, '.tgs')) && (await stat(join(from, f))).size > 500) queue.push(f);
const browser = await chromium.launch();
const lib = await readFile(new URL('../../node_modules/lottie-web/build/player/lottie_svg.min.js', import.meta.url), 'utf8');

// Берёт кадр, на котором подарок виден целиком, обрезает поля и центрирует.
const shot = async ([data, out]) => {
  const S = 512, box = document.createElement('div');
  box.style.cssText = `width:${S}px;height:${S}px`; document.body.replaceChildren(box);
  const a = lottie.loadAnimation({ container: box, renderer: 'svg', loop: false, autoplay: false, animationData: data });
  await new Promise((r) => { if (a.isLoaded) r(); else a.addEventListener('DOMLoaded', r); });
  const cv = document.createElement('canvas'); cv.width = cv.height = S;
  const g0 = cv.getContext('2d', { willReadFrequently: true });
  const frame = async (f) => {
    a.goToAndStop(f, true);
    const svg = box.querySelector('svg'); svg.setAttribute('width', S); svg.setAttribute('height', S);
    const im = new Image(); im.src = `data:image/svg+xml;charset=utf-8,${encodeURIComponent(new XMLSerializer().serializeToString(svg))}`; await im.decode();
    g0.clearRect(0, 0, S, S); g0.drawImage(im, 0, 0, S, S);
    const d = g0.getImageData(0, 0, S, S).data; let n = 0, x0 = S, y0 = S, x1 = 0, y1 = 0;
    for (let y = 0; y < S; y += 2) for (let x = 0; x < S; x += 2) if (d[(y * S + x) * 4 + 3] > 24) { n++; x0 = Math.min(x0, x); x1 = Math.max(x1, x); y0 = Math.min(y0, y); y1 = Math.max(y1, y); }
    return { f, n, x0, y0, x1, y1 };
  };
  const seen = []; for (const k of [0, 0.3, 0.6, 0.99]) seen.push(await frame(Math.floor(k * (a.totalFrames - 1))));
  const pick = seen[0].n > 0.55 * Math.max(...seen.map((s) => s.n)) ? seen[0] : seen.reduce((p, q) => (q.n > p.n ? q : p));
  const best = await frame(pick.f);
  const side = Math.max(best.x1 - best.x0, best.y1 - best.y0) * 1.05, r = document.createElement('canvas'); r.width = r.height = out;
  const g = r.getContext('2d'); g.imageSmoothingQuality = 'high';
  g.drawImage(cv, (best.x0 + best.x1) / 2 - side / 2, (best.y0 + best.y1) / 2 - side / 2, side, side, 0, 0, out, out);
  a.destroy();
  return r.toDataURL('image/webp', 0.86);
};
await Promise.all(Array.from({ length: 4 }, async () => {
  const p = await browser.newPage(); await p.setContent('<body style="margin:0"></body>'); await p.addScriptTag({ content: lib });
  for (let f; (f = queue.shift()); ) {
    try {
      const url = await p.evaluate(shot, [JSON.parse(gunzipSync(await readFile(join(from, f)))), Number(size)]);
      await writeFile(join(to, `${basename(f, '.tgs')}.webp`), Buffer.from(url.split(',')[1], 'base64'));
    } catch (e) { console.error(f, e.message.split('\n')[0]); process.exitCode = 1; }
  }
}));
await browser.close();
