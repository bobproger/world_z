// Из чего складывается кадр: breakdown.mjs <профиль> <ракурс>
import { createRequire } from 'node:module';
import { createServer } from 'node:http';
import { readFileSync, existsSync } from 'node:fs';
const { chromium } = createRequire('/opt/node22/lib/node_modules/')('playwright');
const [, , profile = 'medium', view = '01'] = process.argv;
const T = { html: 'text/html', js: 'text/javascript', css: 'text/css', wasm: 'application/wasm', json: 'application/json' };
const srv = createServer((q, r) => { let f = 'dist' + decodeURIComponent(new URL(q.url, 'http://x').pathname); if (f.endsWith('/')) f += 'index.html'; if (!existsSync(f)) return r.writeHead(404).end(); r.writeHead(200, { 'content-type': T[f.split('.').pop()] ?? 'application/octet-stream' }).end(readFileSync(f)); });
await new Promise((ok) => srv.listen(0, '127.0.0.1', ok));
const br = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const pg = await br.newPage({ viewport: { width: 320, height: 144 } });
await pg.goto(`http://127.0.0.1:${srv.address().port}/?profile=${profile}&fixed`);
await pg.waitForFunction(() => window.__app?.ready, null, { timeout: 100000 });
const r = await pg.evaluate(async (view) => {
  const a = window.__app; a.host.gl.setAnimationLoop(null);
  const v = a.def.views.find((x) => x.name.startsWith(view)), P = a.camera.position.clone().set(...v.p);
  a.freeView = { p: P, yaw: v.yaw, pitch: v.pitch };
  a.renderFrame(0.4); for (let i = 0; i < 40 && a.world.chunks.some((c) => c.loading); i++) await new Promise((r) => setTimeout(r, 100));
  for (let i = 0; i < 12; i++) a.world.update(a.camera, P, a.quality.shadowRadius);
  a.sun.frame = 0; a.renderFrame(0.016);
  const g = a.host.gl.info.render, out = {};
  const fr = a.world.frustum;
  for (const [layer, name] of [[0, 'кадр'], [1, 'отражение'], [2, 'тень']]) {
    const m = (out[name] = {}); let calls = 0, tris = 0;
    a.scene.traverseVisible((o) => {
      if (!o.isMesh || !(o.layers.mask & (1 << layer)) || (o.isInstancedMesh && !o.count)) return;
      if (layer === 2 && !o.castShadow) return;
      if (layer === 0 && o.frustumCulled && !fr.intersectsObject(o)) return;
      const t = ((o.geometry.index?.count ?? o.geometry.attributes.position.count) / 3) * (o.isInstancedMesh ? o.count : 1);
      const k = o.isInstancedMesh ? 'экз ' + (o.material.name || '') : (o.parent?.name || o.name).replace(/_?\d+$/, '') + ' ' + o.material.name;
      const e = (m[k] ??= [0, 0]); e[0]++; e[1] += Math.round(t); calls++; tris += t;
    });
    m['ИТОГО'] = [calls, Math.round(tris)];
  }
  return { calls: g.calls, tris: g.triangles, out };
}, view);
console.log(profile, view, 'вызовов', r.calls, 'треугольников', r.tris);
for (const [n, m] of Object.entries(r.out)) console.log(n, Object.entries(m).sort((x, y) => y[1][1] - x[1][1]).slice(0, 16).map(([k, v]) => `${k}: ${v[0]}/${(v[1] / 1000).toFixed(0)}k`).join('; '));
await br.close(); srv.close();
