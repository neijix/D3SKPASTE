import type { components } from '../api/schema';

type FieldError = components['schemas']['FieldError'];

/** Field errors by path; only paths under `prefix` are kept and the prefix is stripped ('single.' for a save). */
export function errorsByPath(errors: readonly FieldError[] | null | undefined, prefix = ''): Map<string, string> {
  const map = new Map<string, string>();
  for (const e of errors ?? []) {
    if (!e.path.startsWith(prefix)) continue;
    const path = e.path.slice(prefix.length);
    if (!map.has(path)) map.set(path, e.message);
  }
  return map;
}
