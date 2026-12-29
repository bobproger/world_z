// Общая часть проверок: локальный сервер без кэша, браузер, запуск игры.
import { createRequire } from 'node:module';
import { createServer } from 'node:http';
import { createReadStream, createWriteStream, existsSync, statSync } from 'node:fs';
import { extname, join, resolve } from 'node:path';
const { chromium } = createRequire('/opt/node22/lib/node_modules/')('playwright');
const root = resolve(process.env.DIST ?? 'dist');
const mime = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm', '.json': 'application/json', '.ogg': 'audio/ogg', '.glb': 'model/gltf-binary' };
const srv = await new Promise((ok) => { const s = createServer((q, r) => { if (q.method === 'POST' && process.env.SAVE) { q.pipe(createWriteStream(join(process.env.SAVE, q.url.replace(/[^\w.]/g, '')))).on('finish', () => r.writeHead(200).end()); return; } const n = decodeURIComponent(new URL(q.url, 'http://x').pathname); let f = join(root, n); if (!existsSync(f)) f = join(resolve('public'), n); const p = existsSync(f) && statSync(f).isDirectory() ? join(f, 'index.html') : f; if (!(p.startsWith(root) || p.startsWith(resolve('public'))) || !existsSync(p)) { r.writeHead(404).end(); return; } r.writeHead(200, { 'content-type': mime[extname(p)] ?? 'application/octet-stream', 'content-length': statSync(p).size }); createReadStream(p).pipe(r); }).listen(0, '127.0.0.1', () => ok(s)); });
export const base = `http://127.0.0.1:${srv.address().port}/`;
export const GL = ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'];
export const launch = (args = GL) => chromium.launch({ args: [...args, '--autoplay-policy=no-user-gesture-required', '--js-flags=--expose-gc', '--enable-precise-memory-info'] });
export const log = [];
export const requests = new Set();
export async function open(br, { profile = 'low', size = [480, 270], touch = false, before, query = '' } = {}) {
  const cx = await br.newContext({ viewport: { width: size[0], height: size[1] }, hasTouch: touch, isMobile: touch });
  const pg = await cx.newPage();
  pg.on('console', (m) => { if (['error', 'warning'].includes(m.type()) && !/GPU stall/.test(m.text())) log.push(`${m.type()}: ${m.text().slice(0, 400)}`); });
  pg.on('pageerror', (e) => log.push('pageerror: ' + e.message));
  pg.on('request', (r) => requests.add(r.url()));
  pg.on('response', (r) => { if (r.status() >= 400) log.push(`HTTP ${r.status()} ${r.url()}`); });
  if (before) await before(pg);
  await pg.goto(`${base}?${profile ? `profile=${profile}&` : ''}fixed${query}`);
  return pg;
}
export const ready = (pg, t = 100000) => pg.waitForFunction(() => window.__app?.ready, null, { timeout: t });
let bad = 0;
export function check(name, ok, info = '') { if (!ok) bad++; console.log(`${ok ? 'ОК  ' : 'СБОЙ'} ${name}${info !== '' ? ' — ' + (typeof info === 'string' ? info : JSON.stringify(info)) : ''}`); }
export async function finish(br) {
  const l = [...new Set(log)]; l.slice(0, 10).forEach((x) => console.log('  журнал:', x));
  await br.close(); srv.close(); console.log(bad ? `не пройдено: ${bad}` : 'все проверки пройдены'); process.exitCode = bad ? 1 : 0;
}
