import { defineConfig } from 'vite';
// base './' — ресурсы должны открываться и из корня сайта, и из локального пакета Android WebView.
export default defineConfig({
  base: './',
  build: { target: 'es2022', assetsInlineLimit: 0, chunkSizeWarningLimit: 4000, sourcemap: false },
  server: { host: '127.0.0.1', port: 5173 },
  preview: { host: '127.0.0.1', port: 4173 },
});
