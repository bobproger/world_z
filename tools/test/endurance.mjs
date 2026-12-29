// Долгая прогулка с отрисовкой: память, подгрузка страниц земли и стен, переходы LOD. endurance.mjs [профиль] [кругов]
import { check, finish, launch, open, ready } from './lib.mjs';
const [, , profile = 'low', laps = '3'] = process.argv; // кругов не меньше трёх: первый прогревает кэш, сравниваем второй с последним
const br = await launch(), pg = await open(br, { profile, size: [256, 144] });
await ready(pg);
const r = await pg.evaluate(async (laps) => {
  const a = window.__app, V = a.camera.position.constructor; a.host.gl.setAnimationLoop(null); await a.audio.resume(0.3);
  const route = a.def.views.slice(0, 5).concat(a.def.views.slice(9, 11), a.def.views.slice(15, 20)).map((v) => new V(...v.p));
  const mem = () => { for (let i = 0; i < 3; i++) globalThis.gc?.(); const i = a.host.gl.info; return { heap: Math.round(performance.memory.usedJSHeapSize / 1048576), geo: i.memory.geometries, tex: i.memory.textures, prog: i.programs.length, pages: a.world.pages.resident }; };
  const log = [], seen = new Set(); let frames = 0, slow = 0, peakTri = 0, peakCalls = 0;
  for (let l = 0; l < laps; l++) {
    for (let k = 0; k < route.length; k++) {
      const p = route[k], q = route[(k + 1) % route.length], n = Math.max(3, Math.min(9, Math.round(p.distanceTo(q) / 7)));
      for (let s = 0; s < n; s++) { // проходим весь путь короткими отрезками, как быстрый игрок
        const c = p.clone().lerp(q, s / n); a.freeView = { p: c, yaw: Math.atan2(p.x - q.x, p.z - q.z), pitch: 0 }; a.renderFrame(0.1); frames++;
        const i = a.host.gl.info.render; peakTri = Math.max(peakTri, a.world.triangles); peakCalls = Math.max(peakCalls, i.calls); slow += a.world.pages.missing > 0 ? 1 : 0; seen.add(a.world.pages.owner.join()); await new Promise((r) => setTimeout(r, 0));
      }
    }
    await a.settle(4000);
    log.push(mem());
  }
  return { log, frames, swaps: seen.size, failed: a.world.pages.failed, slow, peakTri: Math.round(peakTri), peakCalls, err: a.errors };
}, Math.max(3, +laps));
// Сравниваем с наибольшим из прошлых кругов: сборщик мусора срабатывает когда хочет, и число гуляет.
// Утечка превышала бы прежний максимум на каждом круге.
const L = r.log, y = L.at(-1), top = (k) => Math.max(...L.slice(0, -1).map((m) => m[k])), x = { heap: top('heap'), geo: top('geo'), tex: top('tex') };
check(`${r.frames} кадров по всему кварталу, страницы земли и стен подгружаются и освобождаются`, r.swaps > 20 && r.failed === 0 && !r.err.length, { смен: r.swaps, кадровБезПолнойСтраницы: r.slow, peakTri: r.peakTri, peakCalls: r.peakCalls, err: r.err });
check('память не растёт от круга к кругу', y.heap - x.heap < 12 && y.geo <= x.geo + 4 && y.tex <= x.tex + 1, L);
const lod = await pg.evaluate(() => {
  const a = window.__app, V = a.camera.position.constructor, out = {}; const tri = () => a.world.triangles;
  const c = new V(...a.def.views[2].p), yaw = a.def.views[2].yaw, seq = []; for (let i = 0; i < 24; i++) { a.freeView = { p: c.clone().add(new V((i >> 1) % 2 * 0.25, 0, 0)), yaw, pitch: 0 }; a.renderFrame(0.016); seq.push(tri()); }
  const s = seq.slice(8), e = s.filter((_, i) => i % 4 === 0), o = s.filter((_, i) => i % 4 === 2); // сравниваем кадры одного места
  out.even = [Math.min(...e), Math.max(...e)]; out.odd = [Math.min(...o), Math.max(...o)]; out.rel = Math.abs(e.at(-1) - o.at(-1)) / e.at(-1); return out;
});
check('шаг туда-сюда на 25 см не дёргает LOD', lod.rel < 0.02, lod);
await finish(br);
