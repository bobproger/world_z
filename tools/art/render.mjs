// Рендер подарков: node tools/art/render.mjs [имя ...]. Нужны пакеты three и playwright.
import { createRequire } from 'node:module';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { createServer } from 'node:http';
import { extname, join, normalize } from 'node:path';

const { chromium } = createRequire(import.meta.url)('playwright');
const root = new URL('../../', import.meta.url).pathname;
const only = process.argv.slice(2);
const page$ = `<!doctype html><script type="importmap">{"imports":{"three":"/node_modules/three/build/three.module.js","three/addons/":"/node_modules/three/examples/jsm/"}}</script>
<script type="module">import * as s from '/tools/art/scene.js'; window.art = s;</script>`;
const server = createServer(async (req, res) => {
  if (req.url === '/') return res.setHeader('content-type', 'text/html').end(page$);
  try {
    const file = await readFile(join(root, normalize(new URL(req.url, 'http://x').pathname)));
    res.setHeader('content-type', extname(req.url) === '.js' ? 'text/javascript' : 'application/octet-stream').end(file);
  } catch { res.writeHead(404).end(); }
}).listen(0, '127.0.0.1');
await new Promise((r) => server.once('listening', r));

const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
await mkdir(join(root, 'public/art'), { recursive: true });
const open = async () => {
  const p = await browser.newPage();
  p.on('pageerror', (e) => console.error('page:', e.message));
  await p.goto(`http://127.0.0.1:${server.address().port}/`);
  await p.waitForFunction(() => window.art, null, { timeout: 20000 });
  return p;
};
const first = await open();
const queue = only.length ? only : await first.evaluate(() => Object.keys(window.art.MODELS));
const work = async (p) => {
  for (let n; (n = queue.shift()); ) {
    try {
      const url = await p.evaluate((x) => window.art.render(x), n);
      await writeFile(join(root, `public/art/${n}.webp`), Buffer.from(url.split(',')[1], 'base64'));
    } catch (e) { console.error('не отрисовалось', n, e.message.split('\n')[0]); process.exitCode = 1; }
  }
};
await Promise.all([work(first), open().then(work), open().then(work)]);
await browser.close();
server.close();
