import { cpSync, readFileSync } from 'node:fs';
import { defineConfig, type Plugin } from 'vite';

/**
 * В public/assets лежат и заготовки сцены (GLB, KTX2, маски): из них tools/bake собирает готовые страницы v3. Игре они не нужны,
 * поэтому в сборку копируется только то, что она читает.
 */
const gameAssets = (): Plugin => ({
  name: 'game-assets', apply: 'build',
  closeBundle() {
    if (process.env.NO_PUBLIC) return; // быстрая проверка: тестовый сервер берёт ассеты прямо из public
    const world = JSON.parse(readFileSync('public/assets/world.json', 'utf8')) as { water: { file: string }; exposureMap: { file: string }; colliders: { meshes: Array<{ file: string }> } };
    const list = ['world.json', 'credits.json', 'audio', 'v3', world.water.file, world.exposureMap.file, ...world.colliders.meshes.map((m) => m.file)];
    for (const f of list) cpSync(`public/assets/${f}`, `dist/assets/${f}`, { recursive: true });
  },
});

// base './' — ресурсы должны открываться и из корня сайта, и из локального пакета Android WebView.
export default defineConfig({
  base: './',
  plugins: [gameAssets()],
  build: { target: 'es2022', assetsInlineLimit: 0, chunkSizeWarningLimit: 4000, sourcemap: false, copyPublicDir: false },
  server: { host: '127.0.0.1', port: 5173 },
  preview: { host: '127.0.0.1', port: 4173 },
});
