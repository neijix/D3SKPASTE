// Exact-origin helpers: a granted match pattern ignores nothing here, the port included.

/** `scheme://host[:port]` of an http(s) URL, default port dropped; null for anything else. */
export function originOf(url: string | undefined | null): string | null {
  if (!url) return null;
  try {
    const u = new URL(url);
    return u.protocol === 'https:' || u.protocol === 'http:' ? u.origin : null;
  } catch {
    return null;
  }
}

/**
 * True when one granted pattern is exactly `<origin>/*`: a wildcard host or port, or another
 * port of the same host, never counts. Chrome's own `contains` ignores ports, so this is the check.
 */
export function isExactlyGranted(patterns: readonly string[], origin: string | null): boolean {
  if (origin === null) return false;
  return patterns.some((p) => p.endsWith('/*') && originOf(p.slice(0, -2)) === origin && p.slice(0, -2).indexOf('*') < 0);
}
