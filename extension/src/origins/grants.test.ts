import { describe, expect, it, vi } from 'vitest';
import { canonicalOrigin, grantPattern, hasGrant, reconcile, requestGrant, scriptId, type GrantDeps } from './grants';

function fake(granted: string[] = [], scripts: string[] = [], accept = true, applies = true) {
  const state = { granted: [...granted], scripts: [...scripts] };
  const deps: GrantDeps = {
    permissions: {
      request: vi.fn(async (p) => {
        if (accept && applies) state.granted.push(...p.origins);
        return accept;
      }),
      remove: vi.fn(async (p) => {
        state.granted = state.granted.filter((g) => !p.origins.includes(g));
        return true;
      }),
      getAll: vi.fn(async () => ({ origins: [...state.granted] })),
    },
    scripts: {
      register: vi.fn(async (s) => void state.scripts.push(...s.map((x: { id: string }) => x.id))),
      unregister: vi.fn(async (f) => void (state.scripts = state.scripts.filter((i) => !f.ids.includes(i)))),
      getRegistered: vi.fn(async () => state.scripts.map((id) => ({ id }))),
    },
  };
  return { state, deps };
}

describe('canonicalOrigin / grantPattern', () => {
  it('always writes the port', () => {
    expect(canonicalOrigin('https://jira.example.com')).toBe('https://jira.example.com:443');
    expect(canonicalOrigin('http://jira.example.com:8080')).toBe('http://jira.example.com:8080');
    expect(grantPattern('https://jira.example.com:8443')).toBe('https://jira.example.com:8443/*');
  });
  it.each([
    'https://*.example.com',
    'https://*',
    '<all_urls>',
    'ftp://example.com',
    'https://u:p@example.com',
    'https://example.com/jira',
    'https://example.com/?a=1',
    'https://example.com/#x',
    ' https://example.com',
    'example.com',
    '',
  ])('refuses %s', (raw) => {
    expect(canonicalOrigin(raw)).toBeNull();
    expect(grantPattern(raw)).toBeNull();
  });
});

describe('requestGrant', () => {
  const configured = ['https://jira.example.com', 'http://localhost:8080'];

  it('asks for exactly one origin pattern with its port and registers its script', async () => {
    const { deps, state } = fake();
    const r = await requestGrant('https://jira.example.com', configured, deps);
    expect(r).toEqual({ origin: 'https://jira.example.com:443', granted: true });
    expect(deps.permissions.request).toHaveBeenCalledExactlyOnceWith({ origins: ['https://jira.example.com:443/*'] });
    expect(state.scripts).toEqual([scriptId('https://jira.example.com:443')]);
  });

  it('refuses an origin that is not configured, and a wide one, without asking the browser', async () => {
    const { deps } = fake();
    expect((await requestGrant('https://other.example.com', configured, deps)).reason).toBe('not-configured');
    expect((await requestGrant('https://*', configured, deps)).reason).toBe('invalid');
    expect(deps.permissions.request).not.toHaveBeenCalled();
  });

  it('does not wait on anything before the request (user gesture)', () => {
    const { deps } = fake();
    void requestGrant('https://jira.example.com', configured, deps);
    expect(deps.permissions.request).toHaveBeenCalledTimes(1);
  });

  it('a declined prompt grants nothing and registers nothing', async () => {
    const { deps, state } = fake([], [], false);
    expect((await requestGrant('https://jira.example.com', configured, deps)).reason).toBe('declined');
    expect(state.scripts).toEqual([]);
  });

  it('rechecks the exact origin: a browser that says yes without holding the grant is not believed', async () => {
    const { deps, state } = fake([], [], true, false);
    const r = await requestGrant('https://jira.example.com', configured, deps);
    expect(r).toMatchObject({ granted: false, reason: 'not-verified' });
    expect(state.scripts).toEqual([]);
  });
});

describe('reconcile', () => {
  it('drops the grant and script of a removed server and keeps the configured one', async () => {
    const keep = 'https://jira.example.com:443';
    const gone = 'https://old.example.com:443';
    const { deps, state } = fake([`${keep}/*`, `${gone}/*`], [scriptId(keep), scriptId(gone)]);
    const r = await reconcile(['https://jira.example.com'], deps);
    expect(state.granted).toEqual([`${keep}/*`]);
    expect(state.scripts).toEqual([scriptId(keep)]);
    expect(r.removedGrants).toEqual([`${gone}/*`]);
    expect(r.removedScripts).toEqual([scriptId(gone)]);
  });

  it('drops a wide grant, and a grant of the same host on another port', async () => {
    const { deps, state } = fake(['https://*/*', 'https://jira.example.com:8443/*', 'https://jira.example.com:443/*']);
    await reconcile(['https://jira.example.com'], deps);
    expect(state.granted).toEqual(['https://jira.example.com:443/*']);
  });

  it('registers the script of a granted origin that lost it, and none for an ungranted one', async () => {
    const { deps, state } = fake(['https://jira.example.com:443/*']);
    await reconcile(['https://jira.example.com', 'https://b.example.com'], deps);
    expect(state.scripts).toEqual([scriptId('https://jira.example.com:443')]);
  });

  it('with no server configured removes every http(s) grant', async () => {
    const { deps, state } = fake(['https://jira.example.com:443/*'], [scriptId('https://jira.example.com:443')]);
    await reconcile([], deps);
    expect(state.granted).toEqual([]);
    expect(state.scripts).toEqual([]);
  });
});

describe('a pattern without a port is the default port', () => {
  it('reconcile keeps a default-port grant reported as https://host/* and its script', async () => {
    const { deps, state } = fake(['https://jira.example.com/*']);
    const r = await reconcile(['https://jira.example.com'], deps);
    expect(state.granted).toEqual(['https://jira.example.com/*']);
    expect(r.removedGrants).toEqual([]);
    expect(state.scripts).toEqual([scriptId('https://jira.example.com:443')]);
  });

  it('reconcile removes a stale portless grant exactly as reported, and never keeps a wildcard host', async () => {
    const { deps, state } = fake(['http://old.example.com/*', 'https://*/*', 'https://jira.example.com/*']);
    const r = await reconcile(['https://jira.example.com'], deps);
    expect(r.removedGrants).toEqual(['http://old.example.com/*', 'https://*/*']);
    expect(state.granted).toEqual(['https://jira.example.com/*']);
  });

  it('a portless grant does not cover another port', async () => {
    const { deps } = fake(['https://jira.example.com/*']);
    expect(await hasGrant('https://jira.example.com', deps)).toBe(true);
    expect(await hasGrant('https://jira.example.com:8443', deps)).toBe(false);
  });

  it('requestGrant accepts the port-less form the browser reports', async () => {
    const { deps, state } = fake([], [], true, false);
    state.granted.push('https://jira.example.com/*');
    const r = await requestGrant('https://jira.example.com', ['https://jira.example.com'], deps);
    expect(r).toEqual({ origin: 'https://jira.example.com:443', granted: true });
  });
});
