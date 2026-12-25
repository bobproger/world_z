// Собирает демо для GitHub Pages: node tools/demo/build.mjs [папка], по умолчанию dist/demo.
import { cp, mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import { join, resolve } from 'node:path';

const root = resolve(import.meta.dirname, '../..'), out = resolve(process.argv[2] ?? join(root, 'dist/demo'));
const at = (...p) => join(root, ...p), to = (...p) => join(out, ...p);
await rm(at('dist/demo'), { recursive: true, force: true });
await mkdir(to('src'), { recursive: true });
await mkdir(to('demo'), { recursive: true });
await cp(at('public'), out, { recursive: true, filter: (f) => !f.endsWith('_headers') });
for (const f of ['player.js', 'hub.js']) await writeFile(to('src', f), (await readFile(at('src', f), 'utf8')).replaceAll("'../public/", "'../"));
await cp(at('tools/demo/demo.js'), to('demo.js'));
await cp(at('tools/demo/shim.js'), to('demo/shim.js'));
for (const f of ['sql-wasm.js', 'sql-wasm.wasm']) await cp(at('node_modules/sql.js/dist', f), to('demo', f));
await cp(at('node_modules/sql.js/LICENSE'), to('demo/LICENSE-sql.js.txt'));

const swap = (s, a, b) => { if (!s.includes(a)) throw new Error(`не найдено в index.html: ${a}`); return s.replace(a, b); };
let html = await readFile(at('public/index.html'), 'utf8');
html = swap(html, '<script type="module" src="app.js"></script>', '<script type="importmap">{"imports":{"cloudflare:workers":"./demo/shim.js"}}</script>\n<script src="demo/sql-wasm.js"></script>\n<script type="module" src="demo.js"></script>');
html = swap(html, '<main id="app">', '<p class="demo-note">Демо: всё работает в вашем браузере, без сервера и других игроков</p>\n<main id="app">');
html = swap(html, '<title>GiftLaces</title>', '<title>GiftLaces — демо</title>\n<meta name="robots" content="noindex">\n<style>.demo-note{max-width:520px;margin:0 auto;padding:7px 14px;font-size:13px;line-height:1.3;text-align:center;color:#2c1d00;background:#ffc93d;font-weight:600}</style>');
await writeFile(to('index.html'), html);
console.log(`Демо собрано: ${out}`);
