// Из чего складывается кадр: breakdown.mjs <профиль> <ракурсы через запятую> [повторов; 0 — без времени]
// Треугольники и вызовы считает сам рендерер, поэтому ломтики и отсечение учтены. Доля времени — разница кадра с группой и без неё:
// это программный рендер, годится только для сравнения групп между собой.
import { readFileSync } from 'node:fs';
import { finish, launch, open, ready } from './lib.mjs';
const [, , profile = 'medium', names = '01', reps = '0'] = process.argv;
const cams = JSON.parse(readFileSync('tools/test/cameras.json')).filter((c) => names.split(',').some((n) => c.name.startsWith(n)));
const br = await launch(), pg = await open(br, { profile, size: [640, 288] }); await ready(pg);
const res = await pg.evaluate(async ([cams, reps]) => {
  const a = window.__app, G = a.host.gl, gl = G.getContext(); G.setAnimationLoop(null);
  const group = (n) => /^leaf|^litter/.test(n) ? 'листва и опад' : /^bark/.test(n) ? 'стволы и ветки' : /^(grass|weed)/.test(n) ? 'трава и сорняки' : /^(asphalt|crack|soil|clod|curb)/.test(n) ? 'земля, асфальт, бордюры' : /^(car_|glass_car|tyre)/.test(n) ? 'машины' : n ? 'дома, окна, мелкие предметы' : 'небо';
  let skip = null, rec = null; const draw = G.renderBufferDirect.bind(G);
  G.renderBufferDirect = (cam, sc, geo, mat, obj, grp) => {
    const g = group(obj.material?.name ?? ''); if (skip === g) return;
    const pass = /Depth/.test(mat.type) ? 'тени' : G.getRenderTarget() ? 'отражение' : 'кадр', t = G.info.render.triangles, c = G.info.render.calls; draw(cam, sc, geo, mat, obj, grp);
    if (rec) { const e = (rec[pass + ' | ' + g] ??= [0, 0]); e[0] += G.info.render.triangles - t; e[1] += G.info.render.calls - c; }
  };
  const px = new Uint8Array(4), frame = () => { a.sun.frame = 0; const t = performance.now(); a.renderFrame(0.001); gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, px); return performance.now() - t; };
  const med = () => { frame(); const x = Array.from({ length: reps }, frame).sort((p, q) => p - q); return x[x.length >> 1]; };
  const sum = {}, cost = {}; let full = 0;
  for (const v of cams) {
    const P = a.camera.position.clone().set(...v.p); a.freeView = { p: P, yaw: v.yaw, pitch: v.pitch };
    for (let i = 0; i < 60; i++) { a.renderFrame(0.1); if (i > 5 && !a.world.chunks.some((c) => c.loading)) break; await new Promise((r) => setTimeout(r, 50)); }
    rec = {}; frame(); for (const [k, [t, c]] of Object.entries(rec)) { const e = (sum[k] ??= [0, 0]); e[0] += t / cams.length; e[1] += c / cams.length; } rec = null;
    if (!reps) continue;
    const f = med(); full += f;
    for (const g of new Set(Object.keys(sum).map((k) => k.split(' | ')[1]))) { skip = g; cost[g] = (cost[g] ?? 0) + f - med(); } skip = null;
  }
  return { sum, cost, full };
}, [cams, +reps]);
const all = Object.values(res.sum).reduce((s, e) => s + e[0], 0);
console.log(`== ${profile}, ракурсов ${cams.length}, треугольников в среднем ${Math.round(all / 1000)} тыс.`);
for (const [k, [t, c]] of Object.entries(res.sum).sort((x, y) => y[1][0] - x[1][0])) console.log(`${k.padEnd(42)} ${String(Math.round(t / 1000)).padStart(4)} тыс. ${((100 * t) / all).toFixed(0).padStart(3)} %  вызовов ${c.toFixed(0)}`);
if (res.full) for (const [k, x] of Object.entries(res.cost).sort((x, y) => y[1] - x[1])) console.log(`время | ${k.padEnd(34)} ${((100 * x) / res.full).toFixed(0)} %`);
await finish(br);
