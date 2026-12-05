import { readFileSync } from 'node:fs';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { embed, fetchImage, imageRun, MAX_IMAGE_BYTES, type ImageLoader } from './index';

const page = readFileSync('test-pages/images/page.html', 'utf8');
const img = (id: string): HTMLImageElement => {
  document.body.innerHTML = page;
  return document.getElementById(id) as HTMLImageElement;
};
const never: ImageLoader = () => Promise.reject(new Error('must not load'));
const PNG = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

describe('imageRun', () => {
  it('uses the alt text and never loads the image', async () => {
    expect(await imageRun(img('with-alt'), never)).toEqual({ kind: 'Text', text: 'Priority: High' });
  });

  it('embeds a small PNG data URI', async () => {
    const run = await imageRun(img('png'), never);
    expect(run?.kind).toBe('Image');
    expect(run?.imageData).toMatch(/^data:image\/png;base64,/);
  });

  it('gives nothing for SVG, an empty src, or alt-less unloadable images', async () => {
    expect(await imageRun(img('svg'), never)).toBeNull();
    expect(await imageRun(img('bare'), never)).toBeNull();
    const el = img('with-alt');
    el.removeAttribute('alt');
    expect(await imageRun(el, async () => null)).toBeNull();
  });

  it('embeds a loaded image of the right type and refuses a mismatched one', async () => {
    const el = img('with-alt');
    el.removeAttribute('alt');
    const bytes = Uint8Array.from([...PNG, 1, 2, 3]);
    expect((await imageRun(el, async () => ({ mime: 'image/png', bytes })))?.imageData).toMatch(/^data:image\/png/);
    expect(await imageRun(el, async () => ({ mime: 'image/gif', bytes }))).toBeNull();
    expect(await imageRun(el, async () => ({ mime: 'image/svg+xml', bytes }))).toBeNull();
  });
});

describe('embed', () => {
  it('accepts exactly the limit and refuses one byte more', () => {
    const at = new Uint8Array(MAX_IMAGE_BYTES).fill(1);
    at.set(PNG);
    expect(embed('image/png', at)).not.toBeNull();
    expect(embed('image/png', new Uint8Array(MAX_IMAGE_BYTES + 1).fill(1))).toBeNull();
    const over = new Uint8Array(MAX_IMAGE_BYTES + 1);
    over.set(PNG);
    expect(embed('image/png', over)).toBeNull();
  });

  it('refuses an oversized data URI before decoding', async () => {
    const el = img('png');
    el.setAttribute('src', `data:image/png;base64,${'A'.repeat(200_000)}`);
    expect(await imageRun(el, never)).toBeNull();
  });
});

describe('fetchImage', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('stops reading past the limit when content-length is absent', async () => {
    let pulled = 0;
    const cancel = vi.fn();
    const body = new ReadableStream<Uint8Array>({
      pull(c) {
        pulled++;
        c.enqueue(new Uint8Array(MAX_IMAGE_BYTES / 4 + 1));
      },
      cancel,
    });
    vi.stubGlobal('fetch', vi.fn(async () => new Response(body, { headers: { 'content-type': 'image/png' } })));
    expect(await fetchImage('https://x.example.com/a.png')).toBeNull();
    expect(cancel).toHaveBeenCalled();
    expect(pulled).toBeLessThan(10);
  });

  it('returns the bytes of a small body, with no credentials sent', async () => {
    const f = vi.fn(async () => new Response(new Uint8Array(PNG), { headers: { 'content-type': 'image/png; x=1' } }));
    vi.stubGlobal('fetch', f);
    const r = await fetchImage('https://x.example.com/a.png');
    expect(r?.mime).toBe('image/png');
    expect([...(r?.bytes ?? [])]).toEqual(PNG);
    expect(f).toHaveBeenCalledWith('https://x.example.com/a.png', { credentials: 'omit' });
  });
});
