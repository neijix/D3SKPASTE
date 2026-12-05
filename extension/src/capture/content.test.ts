import { mkdtempSync, readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import { buildExtension } from '../../vite.config';
import { MAX_IMAGE_BYTES } from './images';

describe('content script', () => {
  it('pins MAX_IMAGE_BYTES to Constants.MaxImageBytes', () => {
    const cs = readFileSync(resolve(process.cwd(), '..', 'src', 'D3skPaste.Core', 'Constants.cs'), 'utf8');
    const kib = Number(/const int KiB = (\d+);/.exec(cs)?.[1]);
    const m = /MaxImageBytes = (\d+) \* KiB;/.exec(cs);
    expect(m).not.toBeNull();
    expect(Number(m![1]) * kib).toBe(MAX_IMAGE_BYTES);
  });

  it('is built as one file without imports', async () => {
    const outDir = process.env['D3SKPASTE_EXT_OUT_DIR'] ?? mkdtempSync(join(tmpdir(), 'd3skpaste-ext-'));
    await buildExtension('dev', outDir);
    const js = readFileSync(join(outDir, 'capture', 'content.js'), 'utf8');
    expect(js.length).toBeGreaterThan(500);
    expect(js).not.toMatch(/^\s*import[\s{*"']/m);
    expect(js).not.toMatch(/\bimport\s*\(/);
    expect(js).not.toMatch(/^\s*export[\s{]/m);
    expect(js).toContain('capture-answer');
  }, 120_000);
});
