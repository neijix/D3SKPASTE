import { readFileSync, rmSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { build, type InlineConfig, type Plugin } from 'vite';
import { defineConfig } from 'vitest/config';
import { zipFolder } from './zip.ts';

/**
 * installed and dev are unpacked builds whose `key` fixes their id. store is the Chrome Web Store
 * upload: the installed build without `key` (the store keeps its own), zipped beside its folder.
 */
export type Variant = 'installed' | 'dev' | 'store';
export const variants: readonly Variant[] = ['installed', 'dev', 'store'];

const root = dirname(fileURLToPath(import.meta.url));

// The service worker and the options page are modules and may share chunks; the content script is
// injected as a classic script, cannot import anything, and is built on its own as one IIFE file.
const moduleEntries = {
  background: 'src/background/index.ts',
  options: 'src/options/index.ts',
  origins: 'src/origins/index.ts',
};
const contentEntry = 'src/capture/content.ts';
const iconSizes = [16, 32, 48, 128];

const optionsHtml =
  '<!doctype html>\n<html lang="en"><head><meta charset="utf-8"><title>D3SKPASTE</title></head>' +
  '<body><div id="app"></div><script type="module" src="options.js"></script></body></html>\n';

function readJson(path: string): Record<string, unknown> {
  return JSON.parse(readFileSync(resolve(root, path), 'utf8')) as Record<string, unknown>;
}

/** The shared manifest plus the variant's name and public key (the fixed extension id comes from the key; store has none). */
export function buildManifest(variant: Variant): Record<string, unknown> {
  return { ...readJson('manifest.json'), ...readJson(`public/manifest/${variant}.json`) };
}

function extensionPlugin(variant: Variant, outDir: string): Plugin {
  return {
    name: 'd3skpaste-extension',
    generateBundle() {
      this.emitFile({ type: 'asset', fileName: 'manifest.json', source: JSON.stringify(buildManifest(variant), null, 2) });
      this.emitFile({ type: 'asset', fileName: 'options.html', source: optionsHtml });
      for (const size of iconSizes) {
        const fileName = `icons/icon-${size}.png`;
        this.emitFile({ type: 'asset', fileName, source: readFileSync(resolve(root, 'public', fileName)) });
      }
    },
    async closeBundle() {
      await build({
        configFile: false,
        logLevel: 'warn',
        publicDir: false,
        build: {
          outDir,
          emptyOutDir: false,
          lib: { entry: resolve(root, contentEntry), name: 'd3skPasteContent', formats: ['iife'], fileName: () => 'capture/content.js' },
        },
      });
      if (variant === 'store') {
        const zip = storeZipPath(outDir);
        rmSync(zip, { force: true });
        zipFolder(outDir, zip);
      }
    },
  };
}

/** The Chrome Web Store package of a store build: `D3SKPASTE-<version>-chrome-web-store.zip` beside its folder. */
export function storeZipPath(outDir: string): string {
  return resolve(outDir, '..', `D3SKPASTE-${String(buildManifest('store')['version'])}-chrome-web-store.zip`);
}

export function extensionConfig(variant: Variant, outDir: string): InlineConfig {
  return {
    root,
    publicDir: false,
    plugins: [extensionPlugin(variant, outDir)],
    build: {
      outDir,
      emptyOutDir: true,
      rollupOptions: { input: moduleEntries, output: { entryFileNames: '[name].js' } },
    },
  };
}

export async function buildExtension(variant: Variant, outDir: string): Promise<void> {
  await build({ configFile: false, logLevel: 'warn', ...extensionConfig(variant, outDir) });
}

function variantFromEnv(): Variant {
  const v = process.env['D3SKPASTE_EXT_VARIANT'] ?? 'dev';
  if (!(variants as readonly string[]).includes(v)) throw new Error(`D3SKPASTE_EXT_VARIANT must be ${variants.join(', ')}, got "${v}"`);
  return v as Variant;
}

// `vite build` makes the dev variant into dist/extension/dev; D3SKPASTE_EXT_VARIANT=installed makes the
// installed one into dist/extension/installed; `vite build --mode store` (npm run build:store) the store
// one into dist/extension/store plus its zip; D3SKPASTE_EXT_OUT_DIR overrides the folder (test builds).
export default defineConfig(({ mode }) => {
  const variant = mode === 'store' ? 'store' : variantFromEnv();
  const outDir = process.env['D3SKPASTE_EXT_OUT_DIR'] ?? resolve(root, '../dist/extension', variant);
  return { ...extensionConfig(variant, outDir), test: { environment: 'jsdom', globals: true } };
});
