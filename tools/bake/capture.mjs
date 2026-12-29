// Съёмка из самой игры: capture.mjs trees|variants|env <.cache/v3> [от] [до]. Нужна готовая сборка в dist.
// variants — чёткие снимки каждой породы, trees — свет на каждом дереве, env — шесть граней куба для карт окружения стёкол и машин.
import { existsSync, mkdirSync } from 'node:fs';
const [, , what, dir, from = '0', to = '1e9'] = process.argv;
process.env.SAVE = `${dir}/${what === 'env' ? 'env' : 'crowns'}`; mkdirSync(process.env.SAVE, { recursive: true });
const { launch, open, ready, log } = await import('../test/lib.mjs');
const br = await launch(), pg = await open(br, { profile: what === 'env' ? 'high' : 'low', size: [320, 144] }); await ready(pg);
await pg.evaluate(async () => { const a = window.__app; a.host.gl.setAnimationLoop(null); window.__cap = await a.capture(); });
const list = what !== 'env' ? await pg.evaluate((k) => window.__cap[k], what) : await pg.evaluate(() => window.__app.world.probes);
const t0 = Date.now(); let n = 0;
for (let i = +from; i < Math.min(+to, list.length); i++) {
  const name = `${what[0]}${what === 'env' ? i : list[i].id}.raw`;
  if (existsSync(`${process.env.SAVE}/${name}`) && !process.env.FORCE) continue;
  if (what === 'variants') await pg.evaluate(async ({ t, name }) => { const [w, h, n] = t.bush ? [256, 208, 16] : [448, 640, 24]; await fetch('/' + name, { method: 'POST', body: window.__cap.variant(t.id, w, h, n) }); }, { t: list[i], name });
  else if (what === 'trees') await pg.evaluate(async ({ t, name }) => { const [w, h, n] = t.bush ? [160, 128, 8] : [192, 256, 12]; await fetch('/' + name, { method: 'POST', body: window.__cap.tree(t.id, w, h, n) }); }, { t: list[i], name });
  else await pg.evaluate(async ({ p, i, name }) => {
    const a = window.__app; a.freeView = { p: a.camera.position.clone().set(...p.at), yaw: 0, pitch: 0 }; await a.settle(8000);
    await fetch('/' + name, { method: 'POST', body: window.__cap.cube(p.at, 512, p.car) });
  }, { p: list[i], i, name });
  if (++n % 25 === 0) console.log(what, i + 1, 'из', list.length, ((Date.now() - t0) / n / 1000).toFixed(2), 'с на снимок');
}
console.log('готово', what, n); [...new Set(log)].slice(0, 6).forEach((l) => console.log(l)); await br.close(); process.exit(0);
