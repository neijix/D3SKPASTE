// @vitest-environment node
import { createHash } from 'node:crypto';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { crc32, inflateRawSync } from 'node:zlib';
import { afterAll, describe, expect, it } from 'vitest';
import { buildExtension, buildManifest, storeZipPath, variants as allVariants, type Variant } from '../vite.config';

type Keyed = Exclude<Variant, 'store'>;
const variants: Keyed[] = ['installed', 'dev'];
const keys = JSON.parse(readFileSync(join(__dirname, '../../tests/fixtures/identity/extension-keys.json'), 'utf8')) as Record<
  Keyed,
  { name: string; publicKey: string; id: string }
>;

/** The entries of a zip read through its central directory, each inflated and checked against its CRC. */
function readZip(zip: Buffer): Map<string, Buffer> {
  const end = zip.lastIndexOf(Buffer.from([0x50, 0x4b, 0x05, 0x06]));
  const count = zip.readUInt16LE(end + 10);
  let at = zip.readUInt32LE(end + 16);
  const out = new Map<string, Buffer>();
  for (let i = 0; i < count; i++) {
    expect(zip.readUInt32LE(at)).toBe(0x02014b50);
    const crc = zip.readUInt32LE(at + 16);
    const packedSize = zip.readUInt32LE(at + 20);
    const nameLength = zip.readUInt16LE(at + 28);
    const local = zip.readUInt32LE(at + 42);
    const name = zip.subarray(at + 46, at + 46 + nameLength).toString('utf8');
    expect(zip.readUInt32LE(local)).toBe(0x04034b50);
    const dataAt = local + 30 + zip.readUInt16LE(local + 26) + zip.readUInt16LE(local + 28);
    const data = inflateRawSync(zip.subarray(dataAt, dataAt + packedSize));
    expect(crc32(data), name).toBe(crc);
    out.set(name, data);
    at += 46 + nameLength + zip.readUInt16LE(at + 30) + zip.readUInt16LE(at + 32);
  }
  return out;
}

// Same derivation as the C# Identity: first 16 bytes of SHA-256 over the DER key, nibbles 0-f mapped to a-p.
function extensionId(publicKey: string): string {
  const digest = createHash('sha256').update(Buffer.from(publicKey, 'base64')).digest().subarray(0, 16);
  return [...digest.toString('hex')].map((c) => String.fromCharCode('a'.charCodeAt(0) + parseInt(c, 16))).join('');
}

describe('extension manifest', () => {
  it.each(variants)('%s: key, name and id equal the identity fixture', (v) => {
    const m = buildManifest(v);
    expect(m['key']).toBe(keys[v].publicKey);
    expect(m['name']).toBe(keys[v].name);
    expect(extensionId(m['key'] as string)).toBe(keys[v].id);
  });

  it.each(variants)('%s: MV3 with exactly the permissions the design needs and no required host access', (v) => {
    const m = buildManifest(v);
    expect(m['manifest_version']).toBe(3);
    expect([...(m['permissions'] as string[])].sort()).toEqual(['contextMenus', 'nativeMessaging', 'scripting']);
    expect(m['optional_host_permissions']).toEqual(['https://*/*', 'http://*/*']);
    expect(m['host_permissions']).toBeUndefined();
    expect(m['content_scripts']).toBeUndefined();
    const all = JSON.stringify(m);
    expect(all).not.toContain('<all_urls>');
    expect(all).not.toContain('localhost');
  });

  it('the variants differ only in name and key', () => {
    const strip = (v: Variant) => Object.fromEntries(Object.entries(buildManifest(v)).filter(([k]) => k !== 'name' && k !== 'key'));
    for (const v of allVariants) expect(strip(v)).toEqual(strip('installed'));
  });

  it('store: the installed manifest without key (the Chrome Web Store keeps its own)', () => {
    const { key, ...installed } = buildManifest('installed');
    expect(key).toBeTruthy();
    expect(buildManifest('store')).toEqual(installed);
  });
});

describe('store package', () => {
  const root = mkdtempSync(join(tmpdir(), 'd3skpaste-ext-store-'));
  afterAll(() => rmSync(root, { recursive: true, force: true }));

  it('zips the store build, manifest at the root, beside its folder', async () => {
    const out = join(root, 'store');
    await buildExtension('store', out);
    const zipPath = storeZipPath(out);
    expect(zipPath).toBe(join(root, `D3SKPASTE-${String(buildManifest('store')['version'])}-chrome-web-store.zip`));
    const entries = readZip(readFileSync(zipPath));
    for (const f of ['manifest.json', 'background.js', 'options.html', 'options.js', 'capture/content.js', 'icons/icon-128.png']) {
      expect(entries.get(f), f).toEqual(readFileSync(join(out, f)));
    }
    const manifest = JSON.parse(entries.get('manifest.json')!.toString('utf8')) as Record<string, unknown>;
    expect(manifest['key']).toBeUndefined();
    expect(manifest['name']).toBe('D3SKPASTE');
  }, 120_000);
});

describe('extension build', () => {
  const out = mkdtempSync(join(tmpdir(), 'd3skpaste-ext-'));
  afterAll(() => rmSync(out, { recursive: true, force: true }));

  it('emits an unpacked extension whose content script is one self-contained file', async () => {
    await buildExtension('dev', out);
    const manifest = JSON.parse(readFileSync(join(out, 'manifest.json'), 'utf8')) as Record<string, unknown>;
    expect(manifest['key']).toBe(keys.dev.publicKey);
    for (const f of ['background.js', 'options.html', 'options.js', 'capture/content.js']) {
      expect(existsSync(join(out, f)), f).toBe(true);
    }
    const html = readFileSync(join(out, 'options.html'), 'utf8');
    expect(html).toContain('id="app"');
    expect(html).toContain('src="options.js"');
    const content = readFileSync(join(out, 'capture/content.js'), 'utf8');
    expect(content).not.toMatch(/^\s*import[\s{*"']/m);
    expect(content).not.toMatch(/\bimport\s*\(/);
    expect(content).not.toMatch(/\bfrom\s*["']\.{0,2}\//);
  }, 120_000);
});

describe('extension icons and version', () => {
  it('the manifest version is the Version of Directory.Build.props', () => {
    const props = readFileSync(join(__dirname, '../../Directory.Build.props'), 'utf8');
    const version = /<Version>([^<]+)<\/Version>/.exec(props)?.[1];
    expect(version).toBeTruthy();
    for (const v of variants) expect(buildManifest(v)['version']).toBe(version);
  });

  it.each(variants)('%s: a build holds the four declared icons as PNGs of the declared size', async (v) => {
    const out = mkdtempSync(join(tmpdir(), `d3skpaste-ext-icons-${v}-`));
    try {
      await buildExtension(v, out);
      const icons = buildManifest(v)['icons'] as Record<string, string>;
      expect(Object.keys(icons).sort()).toEqual(['128', '16', '32', '48']);
      for (const [size, path] of Object.entries(icons)) {
        expect(path).toBe(`icons/icon-${size}.png`);
        const png = readFileSync(join(out, path));
        expect(png.subarray(0, 8).toString('hex'), path).toBe('89504e470d0a1a0a');
        expect([png.readUInt32BE(16), png.readUInt32BE(20)], path).toEqual([Number(size), Number(size)]);
      }
    } finally {
      rmSync(out, { recursive: true, force: true });
    }
  }, 120_000);
});
