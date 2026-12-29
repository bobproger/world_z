// Выгружает из работающей игры все собранные шейдеры: shaders.mjs <профиль> <каталог>. Дальше их разбирает mali.py.
import { mkdirSync, writeFileSync } from 'node:fs';
import { finish, launch, open, ready } from '../test/lib.mjs';
const [, , profile = 'low', out = '.cache/mali/low'] = process.argv;
mkdirSync(out, { recursive: true });
const br = await launch(), pg = await open(br, { profile, size: [320, 144] }); await ready(pg);
const list = await pg.evaluate(() => { const gl = window.__app.host.gl; return gl.info.programs.map((p) => { const c = gl.getContext(), [a, b] = c.getAttachedShaders(p.program) ?? []; const src = (t) => [a, b].map((s) => (s && c.getShaderParameter(s, c.SHADER_TYPE) === t ? c.getShaderSource(s) : '')).join(''); return { name: p.name, key: p.id, v: src(c.VERTEX_SHADER), f: src(c.FRAGMENT_SHADER) }; }); });
for (const p of list) { const n = `${out}/${(p.name || 'x').replace(/[^\wа-я]/gi, '_')}_${p.key}`; writeFileSync(`${n}.frag`, p.f); writeFileSync(`${n}.vert`, p.v); }
console.log(profile, 'программ', list.length);
await finish(br);
