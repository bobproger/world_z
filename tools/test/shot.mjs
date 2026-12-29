// Снимки работающей игры: shot.mjs <выход> <профиль> <WxH> <dpr> [имя ракурса или часть…]
// DIST — папка сборки, CAMS — JSON с камерами вместо ракурсов мира (сравнение до и после снимается одними камерами).
import { createRequire } from 'node:module';
import { createServer } from 'node:http';
import { createReadStream, existsSync, mkdirSync, readFileSync, statSync } from 'node:fs';
import { extname, join, resolve } from 'node:path';
const { chromium } = createRequire('/opt/node22/lib/node_modules/')('playwright');
const [, , out = '.cache/shots', profile = 'high', size = '1200x540', dpr = '1', ...only] = process.argv;
const root = resolve(process.env.DIST ?? 'dist');
const type = process.env.JPG ? 'image/jpeg' : 'image/png'; // для документации PNG слишком велик
const cams = process.env.CAMS ? JSON.parse(readFileSync(process.env.CAMS, 'utf8')) : null;
const mime = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm', '.json': 'application/json', '.ogg': 'audio/ogg', '.glb': 'model/gltf-binary' };
export const serve = () => new Promise((ok) => { const s = createServer((q, r) => { const n = decodeURIComponent(new URL(q.url, 'http://x').pathname); let f = join(root, n); if (!existsSync(f)) f = join(resolve('public'), n); const p = existsSync(f) && statSync(f).isDirectory() ? join(f, 'index.html') : f; if (!(p.startsWith(root) || p.startsWith(resolve('public'))) || !existsSync(p)) { r.writeHead(404).end(); return; } r.writeHead(200, { 'content-type': mime[extname(p)] ?? 'application/octet-stream', 'content-length': statSync(p).size }); createReadStream(p).pipe(r); }).listen(0, '127.0.0.1', () => ok(s)); });
const srv = await serve();
const [w, h] = size.split('x').map(Number);
mkdirSync(out, { recursive: true });
const t0 = Date.now();
const br = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist', '--autoplay-policy=no-user-gesture-required'] });
const pg = await br.newPage({ viewport: { width: w, height: h }, deviceScaleFactor: +dpr });
const log = [];
pg.on('console', (m) => { if (['error', 'warning'].includes(m.type())) log.push(`${m.type()}: ${m.text().slice(0, 1500)}`); });
pg.on('pageerror', (e) => log.push('pageerror: ' + e.message));
pg.on('requestfailed', (r) => log.push('запрос: ' + r.url()));
pg.on('response', (r) => { if (r.status() >= 400) log.push(`HTTP ${r.status()} ${r.url()}`); });
await pg.goto(`http://127.0.0.1:${srv.address().port}/?profile=${profile}&fixed`);
const ok = await pg.waitForFunction(() => window.__app?.ready || document.querySelector('.fail, .failure, [data-fail]') || window.__app?.errors.length, null, { timeout: 100000 }).then(() => true, () => false);
const st = await pg.evaluate(() => ({ ready: window.__app.ready, errors: window.__app.errors }));
console.log(`загрузка ${((Date.now() - t0) / 1000).toFixed(1)} с`, ok, JSON.stringify(st));
if (st.ready) {
  const views = await pg.evaluate((cams) => { const a = window.__app; a.host.gl.setAnimationLoop(null); if (cams) a.def.views = cams; return a.def.views.map((v) => v.name); }, cams);
  for (const n of views.filter((v) => !only.length || only.some((o) => v.includes(o)))) {
    const t1 = Date.now();
    const r = await pg.evaluate(async ({ n, type }) => {
      const process_rep = (a) => ({ кадр: a.world.report(), отражение: a.world.report(true) });
      const a = window.__app, v = a.def.views.find((x) => x.name === n), P = a.camera.position.clone().set(...v.p);
      a.freeView = { p: P, yaw: v.yaw, pitch: v.pitch };
      document.querySelector('#ui').style.display = 'none'; document.querySelector('#touch').style.display = 'none';
      await a.settle(8000); a.renderFrame(0.4); a.renderFrame(0.016);
      const c = a.host.gl.domElement, g = a.host.gl.info;
      return { url: c.toDataURL(type, 0.92), calls: g.render.calls, tris: Math.round(a.world.triangles), obj: a.world.visibleObjects, rep: process_rep(a) };
    }, { n, type });
    (await import('node:fs')).writeFileSync(join(out, n + (type === 'image/jpeg' ? '.jpg' : '.png')), Buffer.from(r.url.split(',')[1], 'base64'));
    console.log(n, `вызовов ${r.calls}, треугольников ${r.tris}, объектов ${r.obj}, ${((Date.now() - t1) / 1000).toFixed(1)} с`);
    if (process.env.REP) console.log(Object.entries(r.rep).map(([k, v]) => k + ': ' + Object.entries(v).filter((x) => x[1][0]).map(([a, b]) => `${a} ${(b[0] / 1000).toFixed(0)}k/${b[1]}`).join(', ')).join('\n'));
  }
}
[...new Set(log)].slice(0, 12).forEach((l) => console.log(l));
await br.close(); srv.close();
