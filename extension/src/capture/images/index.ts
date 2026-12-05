// Capture, images (row 42): what one <img> in a captured cell becomes. The alt text wins; without it,
// a PNG, GIF or JPEG within the image limit is embedded as a base64 data URI; anything else gives nothing.
// The app checks the bytes again (HtmlBlocks.Image): this side only keeps oversized or foreign data off the wire.
import type { CellRun } from '../../messages';

/** Equal to Constants.MaxImageBytes (64 KiB). */
export const MAX_IMAGE_BYTES = 64 * 1024;

const DATA_URI = /^data:(image\/(?:png|gif|jpeg));base64,([A-Za-z0-9+/]*={0,2})$/i;

const SIGNATURES: Record<string, number[]> = {
  'image/png': [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a],
  'image/gif': [0x47, 0x49, 0x46, 0x38],
  'image/jpeg': [0xff, 0xd8, 0xff],
};

/** Fetches the bytes of a non-data image; null when it cannot be read. Replaceable in tests. */
export type ImageLoader = (url: string) => Promise<{ mime: string; bytes: Uint8Array } | null>;

const toBase64 = (bytes: Uint8Array): string => {
  let binary = '';
  for (let i = 0; i < bytes.length; i += 0x8000) binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  return btoa(binary);
};

/** The data URI of a checked image, or null: wrong type, signature not matching the type, or over the limit. */
export function embed(mime: string, bytes: Uint8Array): string | null {
  const type = mime.toLowerCase();
  const sig = SIGNATURES[type];
  if (!sig || bytes.length === 0 || bytes.length > MAX_IMAGE_BYTES) return null;
  if (!sig.every((b, i) => bytes[i] === b)) return null;
  return `data:${type};base64,${toBase64(bytes)}`;
}

function fromDataUri(src: string): string | null {
  // A base64 string of 64 KiB is ~87 KiB: refuse before decoding what can never fit.
  if (src.length > Math.ceil((MAX_IMAGE_BYTES * 4) / 3) + 64) return null;
  const m = DATA_URI.exec(src);
  if (!m) return null;
  try {
    const raw = atob(m[2]!);
    return embed(m[1]!, Uint8Array.from(raw, (c) => c.charCodeAt(0)));
  } catch {
    return null;
  }
}

/** The body, read chunk by chunk; null (reader cancelled) as soon as it passes the limit. */
async function readLimited(res: Response): Promise<Uint8Array | null> {
  if (!res.body) return new Uint8Array(await res.arrayBuffer());
  const reader = res.body.getReader();
  const chunks: Uint8Array[] = [];
  let total = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    total += value.length;
    if (total > MAX_IMAGE_BYTES) {
      await reader.cancel();
      return null;
    }
    chunks.push(value);
  }
  const bytes = new Uint8Array(total);
  let at = 0;
  for (const c of chunks) {
    bytes.set(c, at);
    at += c.length;
  }
  return bytes;
}

/** The default loader: http(s) only, no credentials, never more than the limit read. */
export const fetchImage: ImageLoader = async (url) => {
  if (!/^https?:\/\//i.test(url)) return null;
  try {
    const res = await fetch(url, { credentials: 'omit' });
    if (!res.ok) return null;
    const length = Number(res.headers.get('content-length') ?? 0);
    if (length > MAX_IMAGE_BYTES) return null;
    const bytes = await readLimited(res);
    if (bytes === null) return null;
    return { mime: (res.headers.get('content-type') ?? '').split(';')[0]!.trim(), bytes };
  } catch {
    return null;
  }
};

/** The run for one image: its alt text, else the embedded image, else null (nothing is captured). */
export async function imageRun(img: HTMLImageElement, load: ImageLoader = fetchImage): Promise<CellRun | null> {
  const alt = (img.getAttribute('alt') ?? '').trim();
  if (alt) return { kind: 'Text', text: alt };
  const src = (img.getAttribute('src') ?? '').trim();
  if (!src) return null;
  let data: string | null;
  if (/^data:/i.test(src)) data = fromDataUri(src);
  else {
    const loaded = await load(img.src || src);
    data = loaded ? embed(loaded.mime, loaded.bytes) : null;
  }
  return data ? { kind: 'Image', text: '', imageData: data } : null;
}
