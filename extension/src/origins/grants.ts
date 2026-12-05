// Per-origin access to Jira pages. The manifest declares wide optional host permissions only (nothing
// is granted at install); here one exact origin, port always included, is requested on a click, then
// rechecked in code, and grants and content scripts of origins the app no longer configures are dropped.

export interface PermissionsApi {
  request(p: { origins: string[] }): Promise<boolean>;
  remove(p: { origins: string[] }): Promise<boolean>;
  getAll(): Promise<{ origins?: string[] | undefined }>;
}

export interface RegisteredScript {
  id: string;
  matches?: string[] | undefined;
}

export interface ScriptsApi {
  register(scripts: { id: string; matches: string[]; js: string[]; allFrames: boolean; runAt: 'document_start' | 'document_idle' }[]): Promise<void>;
  unregister(filter: { ids: string[] }): Promise<void>;
  getRegistered(): Promise<RegisteredScript[]>;
}

export interface GrantDeps {
  permissions: PermissionsApi;
  scripts: ScriptsApi;
}

export const SCRIPT_PREFIX = 'd3skpaste-capture-';
export const CONTENT_SCRIPT_FILE = 'capture/content.js';

const DEFAULT_PORTS: Record<string, string> = { 'http:': '80', 'https:': '443' };

/** `scheme://host:port` with the port always written, or null when the text is not exactly one http(s) origin. */
export function canonicalOrigin(raw: string): string | null {
  if (typeof raw !== 'string' || raw !== raw.trim() || raw.includes('*')) return null;
  let url: URL;
  try {
    url = new URL(raw);
  } catch {
    return null;
  }
  const defaultPort = DEFAULT_PORTS[url.protocol];
  if (defaultPort === undefined) return null;
  if (url.username !== '' || url.password !== '' || url.search !== '' || url.hash !== '') return null;
  if (url.pathname !== '/' || url.hostname === '') return null;
  return `${url.protocol}//${url.hostname}:${url.port || defaultPort}`;
}

/** The match pattern of one exact origin: port included, whole origin only. */
export function grantPattern(raw: string): string | null {
  const origin = canonicalOrigin(raw);
  return origin === null ? null : `${origin}/*`;
}

/**
 * The exact origin a granted pattern covers, port written, or null for anything wider. Chrome reports a
 * default-port grant as `https://host/*`: without a port a pattern means the scheme's default port, not
 * every port, so it is canonicalized before comparing. A wildcard host or a non-http scheme stays null.
 */
function grantedOrigin(pattern: string): string | null {
  return pattern.endsWith('/*') ? canonicalOrigin(pattern.slice(0, -2)) : null;
}

/** True when a granted pattern is exactly the grant of one configured origin. */
function patternMatchesAny(pattern: string, configured: readonly string[]): boolean {
  const origin = grantedOrigin(pattern);
  return origin !== null && configured.includes(origin);
}

function canonicalList(origins: readonly string[]): string[] {
  const out: string[] = [];
  for (const o of origins) {
    const c = canonicalOrigin(o);
    if (c !== null && !out.includes(c)) out.push(c);
  }
  return out;
}

export const scriptId = (origin: string): string => `${SCRIPT_PREFIX}${origin}`;

/** Whether the browser holds exactly this origin's grant now. */
export async function hasGrant(origin: string, deps: GrantDeps): Promise<boolean> {
  const canonical = canonicalOrigin(origin);
  if (canonical === null) return false;
  const all = await deps.permissions.getAll();
  return (all.origins ?? []).some((p) => grantedOrigin(p) === canonical);
}

export interface GrantOutcome {
  origin: string;
  granted: boolean;
  reason?: 'invalid' | 'not-configured' | 'declined' | 'not-verified';
}

/**
 * Asks for one origin. Call it straight from a click handler: nothing is awaited before the request,
 * which the browser only accepts inside a user gesture.
 */
export async function requestGrant(raw: string, configured: readonly string[], deps: GrantDeps): Promise<GrantOutcome> {
  const origin = canonicalOrigin(raw);
  if (origin === null) return { origin: raw, granted: false, reason: 'invalid' };
  if (!canonicalList(configured).includes(origin)) return { origin, granted: false, reason: 'not-configured' };
  const pattern = `${origin}/*`;
  const accepted = await deps.permissions.request({ origins: [pattern] });
  if (!accepted) return { origin, granted: false, reason: 'declined' };
  // The browser's answer is not trusted alone: the exact grant must be there.
  if (!(await hasGrant(origin, deps))) return { origin, granted: false, reason: 'not-verified' };
  await ensureScript(origin, deps);
  return { origin, granted: true };
}

async function ensureScript(origin: string, deps: GrantDeps): Promise<void> {
  const id = scriptId(origin);
  const existing = await deps.scripts.getRegistered();
  if (existing.some((s) => s.id === id)) return;
  await deps.scripts.register([{ id, matches: [`${origin}/*`], js: [CONTENT_SCRIPT_FILE], allFrames: true, runAt: 'document_start' }]);
}

export interface ReconcileResult {
  removedGrants: string[];
  removedScripts: string[];
  addedScripts: string[];
}

/** Drops grants and content scripts of origins the app no longer configures; re-registers the script of each granted one. */
export async function reconcile(configuredRaw: readonly string[], deps: GrantDeps): Promise<ReconcileResult> {
  const configured = canonicalList(configuredRaw);
  const result: ReconcileResult = { removedGrants: [], removedScripts: [], addedScripts: [] };

  const granted = (await deps.permissions.getAll()).origins ?? [];
  const stale = granted.filter((p) => /^https?:\/\//.test(p) && !patternMatchesAny(p, configured));
  for (const pattern of stale) {
    if (await deps.permissions.remove({ origins: [pattern] })) result.removedGrants.push(pattern);
  }

  const registered = await deps.scripts.getRegistered();
  const keep = new Set<string>();
  for (const origin of configured) if (await hasGrant(origin, deps)) keep.add(scriptId(origin));
  const drop = registered.filter((s) => s.id.startsWith(SCRIPT_PREFIX) && !keep.has(s.id)).map((s) => s.id);
  if (drop.length > 0) {
    await deps.scripts.unregister({ ids: drop });
    result.removedScripts.push(...drop);
  }
  for (const id of keep) {
    if (!registered.some((s) => s.id === id)) {
      await ensureScript(id.slice(SCRIPT_PREFIX.length), deps);
      result.addedScripts.push(id);
    }
  }
  return result;
}

/** The browser's real APIs, as the seams. */
export function chromeDeps(): GrantDeps {
  return {
    permissions: chrome.permissions,
    scripts: {
      register: (s) => chrome.scripting.registerContentScripts(s),
      unregister: (f) => chrome.scripting.unregisterContentScripts(f),
      getRegistered: () => chrome.scripting.getRegisteredContentScripts(),
    },
  };
}
