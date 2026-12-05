import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

// The built pages land in the git-ignored /dist/ at the repo root; the API serves them from one origin.
// The dev server proxies /api to the app's loopback port (dev identity port; D3SKPASTE_API overrides it).
const api = process.env['D3SKPASTE_API'] ?? 'http://127.0.0.1:4871';

export default defineConfig({
  plugins: [react()],
  build: { outDir: '../dist/web', emptyOutDir: true },
  server: { proxy: { '/api': { target: api, changeOrigin: false } } },
  test: { environment: 'jsdom', globals: true },
});
