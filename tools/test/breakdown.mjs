// Из чего складывается кадр: breakdown.mjs <профиль> <ракурсы через запятую>. Треугольники и куски по видам — в кадре и в отражении.
import { readFileSync } from 'node:fs';
import { finish, launch, open, ready } from './lib.mjs';
const [, , profile = 'medium', names = '01'] = process.argv;
const cams = JSON.parse(readFileSync('tools/test/cameras.json')).filter((c) => names.split(',').some((n) => c.name.startsWith(n)));
const br = await launch(), pg = await open(br, { profile, size: [640, 288] }); await ready(pg);
const sum = await pg.evaluate(async (cams) => {
  const a = window.__app, sum = {}; a.host.gl.setAnimationLoop(null);
  for (const v of cams) {
    a.freeView = { p: a.camera.position.clone().set(...v.p), yaw: v.yaw, pitch: v.pitch }; await a.settle(5000); a.renderFrame(0.05);
    for (const [pass, r] of [['кадр', a.world.report()], ['отражение', a.world.report(true)]]) for (const [k, [t, c]] of Object.entries(r)) { const e = (sum[`${pass} | ${k}`] ??= [0, 0]); e[0] += t / cams.length; e[1] += c / cams.length; }
  }
  return sum;
}, cams);
const all = Object.values(sum).reduce((s, e) => s + e[0], 0);
console.log(`== ${profile}, ракурсов ${cams.length}, треугольников в среднем ${Math.round(all / 1000)} тыс.`);
for (const [k, [t, c]] of Object.entries(sum).sort((x, y) => y[1][0] - x[1][0]).filter((x) => x[1][0])) console.log(`${k.padEnd(32)} ${String(Math.round(t / 1000)).padStart(4)} тыс. ${((100 * t) / all).toFixed(0).padStart(3)} %  кусков ${c.toFixed(0)}`);
await finish(br);
