// Дрожь картинки: node tools/test/stability.mjs <сборка> <профиль> <ракурсы через запятую>. Камера идёт по сантиметру за кадр, считаем среднюю |вторую разность| яркости.
import { createRequire } from 'node:module'; import { createServer } from 'node:http'; import { createReadStream, existsSync, statSync, readFileSync } from 'node:fs'; import { extname, join, resolve } from 'node:path';
const { chromium } = createRequire('/opt/node22/lib/node_modules/')('playwright');
const [, , dir, prof, names] = process.argv; const root = resolve(dir); const mime = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm', '.json': 'application/json' };
const srv = createServer((q, r) => { let f = join(root, decodeURIComponent(new URL(q.url, 'http://x').pathname)); if (existsSync(f) && statSync(f).isDirectory()) f = join(f, 'index.html'); if (!existsSync(f)) return r.writeHead(404).end(); r.writeHead(200, { 'content-type': mime[extname(f)] ?? 'application/octet-stream' }); createReadStream(f).pipe(r); }); await new Promise((r) => srv.listen(0, r));
const br = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const pg = await br.newPage({ viewport: { width: 1000, height: 440 } });
await pg.goto(`http://127.0.0.1:${srv.address().port}/?profile=${prof}&fixed`); await pg.waitForFunction(() => window.__app?.ready, null, { timeout: 180000 });
const cams = JSON.parse(readFileSync('tools/test/cameras.json'));
for (const n of names.split(',')) {
  const v = cams.find((c) => c.name.startsWith(n));
  const r = await pg.evaluate(async (v) => { const a = window.__app; a.host.gl.setAnimationLoop(null);
    const P = a.camera.position.clone().set(...v.p); a.freeView = { p: P, yaw: v.yaw, pitch: v.pitch }; a.camera.position.copy(P); a.world.update(a.camera, P, 0); for (let i = 0; i < 80 && a.world.chunks.some((c) => c.loading); i++) await new Promise((r) => setTimeout(r, 100));
    a.world.fields.forEach((x) => x.f.prime?.(P, x.kind === 'grass' ? a.quality.grassRadius : a.quality.debrisRadius)); a.renderFrame(0.4);
    const gl = a.host.gl.getContext(), W = gl.drawingBufferWidth, H = gl.drawingBufferHeight, F = [];
    for (let k = 0; k < 10; k++) { a.freeView.p.x -= Math.sin(v.yaw) * .01; a.freeView.p.z -= Math.cos(v.yaw) * .01; a.renderFrame(1 / 30); const b = new Uint8Array(W * H * 4); gl.readPixels(0, 0, W, H, gl.RGBA, gl.UNSIGNED_BYTE, b); const l = new Float32Array(W * H); for (let i = 0; i < W * H; i++) l[i] = .299 * b[i * 4] + .587 * b[i * 4 + 1] + .114 * b[i * 4 + 2]; F.push(l); }
    const M = new Float32Array(W * H); let s = 0, hot = 0; for (let k = 1; k < 9; k++) for (let i = 0; i < W * H; i++) M[i] += Math.abs(F[k - 1][i] - 2 * F[k][i] + F[k + 1][i]) / 8;
    for (let i = 0; i < W * H; i++) { s += M[i]; if (M[i] > 24) hot++; }
    return { mean: +(s / W / H).toFixed(2), hot: +(100 * hot / W / H).toFixed(2) }; }, v);
  console.log(dir, prof, n, 'дрожь', r.mean, 'горячих %', r.hot);
}
await br.close(); srv.close();
