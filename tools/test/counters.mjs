// Счётчики кадра по всем ракурсам: counters.mjs <профиль…> → таблица. Это объём работы для GPU, а не скорость: FPS в программном рендере ничего не значит.
import { finish, launch, open, ready } from './lib.mjs';
const br = await launch();
for (const profile of process.argv.slice(2).length ? process.argv.slice(2) : ['low', 'medium', 'high', 'ultra']) {
  const pg = await open(br, { profile, size: [192, 88] }); await ready(pg);
  const r = await pg.evaluate(async () => {
    const a = window.__app, V = a.camera.position.constructor, g = a.host.gl.info; a.host.gl.setAnimationLoop(null); const out = [];
    for (const v of a.def.views) {
      a.freeView = { p: new V(...v.p), yaw: v.yaw, pitch: v.pitch }; await a.settle(3000); a.renderFrame(0.05); // отражение обновляется в каждом кадре — считаем вместе с ним
      out.push([g.render.calls, a.world.triangles, Object.values(a.world.report(true)).reduce((s, x) => s + x[0], 0)]);
    }
    return { out, tex: g.memory.textures, geo: g.memory.geometries, prog: g.programs.length, mb: Math.round(a.world.memory / 1048576) };
  });
  const c = r.out.map((x) => x[0]).sort((a, b) => a - b), t = r.out.map((x) => x[1]).sort((a, b) => a - b), e = r.out.map((x) => x[2]).sort((a, b) => a - b), m = (x) => x[x.length >> 1], k = (x) => Math.round(x / 1000);
  console.log(`| ${profile.toUpperCase()} | ${m(c)} / ${c.at(-1)} | ${k(m(t))} / ${k(t.at(-1))} тыс. | ${k(m(e))} / ${k(e.at(-1))} тыс. | ${r.tex} | ${r.mb} МБ | ${r.prog} |`);
  await pg.context().close();
}
await finish(br);
