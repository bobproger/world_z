#!/usr/bin/env node
/**
 * Карта экспозиции: насколько светлым выходит кадр из каждой точки квартала в восьми направлениях.
 * Измеряем саму игру (dist, профиль LOW; хватает дальних страниц — яркость у них та же), чтобы на телефоне не читать кадр обратно с видеопамяти.
 *   node tools/world/exposure.mjs [шаг_м]
 */
import { createRequire } from 'node:module'; import { createServer } from 'node:http'; import { createReadStream, existsSync, readFileSync, statSync, writeFileSync } from 'node:fs'; import { extname, join, resolve } from 'node:path';
const require = createRequire(import.meta.url); let pw; try { pw = require('playwright'); } catch { pw = createRequire('/opt/node22/lib/node_modules/')('playwright'); }
const root = resolve('dist'), cell = Number(process.argv[2] ?? 4), DIRS = 8, JOBS = 3;
const def = JSON.parse(readFileSync('public/assets/world.json')), mime = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm', '.json': 'application/json' };
const srv = createServer((q, r) => { let f = join(root, decodeURIComponent(new URL(q.url, 'http://x').pathname)); if (existsSync(f) && statSync(f).isDirectory()) f = join(f, 'index.html'); if (!existsSync(f)) f = join(resolve('public'), decodeURIComponent(new URL(q.url, 'http://x').pathname)); if (!existsSync(f)) return r.writeHead(404).end(); r.writeHead(200, { 'content-type': mime[extname(f)] ?? 'application/octet-stream' }); createReadStream(f).pipe(r); });
await new Promise((k) => srv.listen(0, '127.0.0.1', k));
const B = def.bounds, [x0, z0, w, h] = [B.min[0], B.min[2], B.max[0] - B.min[0], B.max[2] - B.min[2]], nx = Math.ceil(w / cell), nz = Math.ceil(h / cell), L = new Float32Array(nx * nz * DIRS).fill(NaN);
const inside = (x, z) => (def.blocks ?? []).some(([cx, cz, a, b, dx, dz]) => { const p = x - cx, q = z - cz; return Math.abs(p * dx + q * dz) < a + .4 && Math.abs(-p * dz + q * dx) < b + .4; });
const P = []; for (let j = 0; j < nz; j++) for (let k = 0; k < nx; k++) { const i = j & 1 ? nx - 1 - k : k, x = x0 + (i + .5) * cell, z = z0 + (j + .5) * cell; if (!inside(x, z)) P.push([x, z, (j * nx + i) * DIRS]); }
const br = await pw.chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
await Promise.all(Array.from({ length: JOBS }, async (_, job) => {
  const mine = P.slice(Math.floor(P.length * job / JOBS), Math.floor(P.length * (job + 1) / JOBS));
  const pg = await br.newPage({ viewport: { width: 200, height: 90 } });
  await pg.goto(`http://127.0.0.1:${srv.address().port}/?profile=low&fixed`); await pg.waitForFunction(() => window.__app?.ready, null, { timeout: 180000 });
  await pg.evaluate(() => { const a = window.__app; a.host.gl.setAnimationLoop(null); a.exposureMap = null; });
  for (const [x, z, o] of mine) {
    const r = await pg.evaluate(async ([x, z, n]) => {
      const a = window.__app, V = a.camera.position.clone().set(x, 1.6, z), gl = a.host.gl.getContext(), W = gl.drawingBufferWidth, H = gl.drawingBufferHeight, px = new Uint8Array(W * H * 4), out = [];
      a.freeView = { p: V, yaw: 0, pitch: -.06 }; 
      for (let d = 0; d < n; d++) {
        a.freeView.yaw = d / n * Math.PI * 2; a.renderFrame(0.016);
        gl.readPixels(0, 0, W, H, gl.RGBA, gl.UNSIGNED_BYTE, px);
        let s = 0, c = 0;
        for (let y = 0; y < H; y += 2) for (let q = 0; q < W; q += 2) { // середина кадра важнее краёв, как у замера камеры
          const i = (y * W + q) * 4, l = .2126 * (px[i] / 255) ** 2.2 + .7152 * (px[i + 1] / 255) ** 2.2 + .0722 * (px[i + 2] / 255) ** 2.2, k = 1.25 - Math.hypot(q / W - .5, y / H - .45);
          s += Math.log2(Math.max(l, .002)) * k; c += k;
        }
        out.push(s / c);
      }
      return out;
    }, [x, z, DIRS]);
    L.set(r, o);
  }
  await pg.close();
}));
await br.close(); srv.close();
const known = L.filter(Number.isFinite).sort(), mid = known[known.length >> 1], q = (p) => known[Math.floor((known.length - 1) * p)].toFixed(2);
// Сглаживание по соседним точкам и направлениям: экспозиция не должна прыгать от одного куста.
let E = Float32Array.from(L, (v) => (Number.isFinite(v) ? mid - v : NaN));
for (let pass = 0; pass < 3; pass++) E = E.map((v, i) => {
  const d = i % DIRS, c = (i - d) / DIRS, x = c % nx, z = (c - x) / nx; let s = 0, k = 0;
  const add = (X, Z, D, g) => { if (X < 0 || Z < 0 || X >= nx || Z >= nz) return; const t = E[(Z * nx + X) * DIRS + (D + DIRS) % DIRS]; if (Number.isFinite(t)) { s += t * g; k += g; } };
  add(x, z, d, 4); add(x, z, d - 1, 1); add(x, z, d + 1, 1); add(x - 1, z, d, 1); add(x + 1, z, d, 1); add(x, z - 1, d, 1); add(x, z + 1, d, 1);
  return k ? s / k : v;
});
// Камера и глаз исправляют кадр лишь частично: тень остаётся тенью.
const out = Int8Array.from(E, (v) => Math.round(64 * (Number.isFinite(v) ? Math.max(-.40, Math.min(.85, v * .55)) : 0)));
writeFileSync('public/assets/exposure.bin', out); if (existsSync('dist/assets')) writeFileSync('dist/assets/exposure.bin', out);
const s = [...out].sort((a, b) => a - b); console.log(`точек ${P.length}, яркость log2 (5–50–95 %) ${q(.05)} ${q(.5)} ${q(.95)}; поправка EV ${(s[s.length * .05 | 0] / 64).toFixed(2)} … ${(s[s.length * .95 | 0] / 64).toFixed(2)}`);
