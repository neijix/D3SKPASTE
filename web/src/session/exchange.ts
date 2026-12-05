import { api, ApiError, clearTabSecret, readTabSecret, storeTabSecret, unwrap } from '../api/client';

/**
 * Takes the one-time token out of the address fragment (`#token=...`) and removes the fragment at once,
 * so the token never stays in the address bar or history. Returns null when there is none.
 */
export function takeFragmentToken(): string | null {
  const raw = window.location.hash.replace(/^#/, '');
  if (raw === '') return null;
  const token = new URLSearchParams(raw).get('token');
  window.history.replaceState(window.history.state, '', window.location.pathname + window.location.search);
  return token === null || token === '' ? null : token;
}

export type SessionState = { kind: 'ready' } | { kind: 'signedOut'; error?: unknown };

// StrictMode runs effects twice; the fragment is gone after the first read, so the first attempt is shared.
let pending: Promise<SessionState> | null = null;

async function start(): Promise<SessionState> {
  const token = takeFragmentToken();
  try {
    if (token !== null) {
      const { tabSecret } = unwrap(await api.POST('/api/session', { body: { token } }));
      storeTabSecret(tabSecret);
      return { kind: 'ready' };
    }
    if (readTabSecret() === null) return { kind: 'signedOut' };
    const check = await api.GET('/api/session');
    if (check.response.status === 401) {
      clearTabSecret();
      return { kind: 'signedOut' };
    }
    unwrap(check);
    return { kind: 'ready' };
  } catch (error) {
    if (error instanceof ApiError && error.problem.status === 401) clearTabSecret();
    return { kind: 'signedOut', error };
  }
}

/** Opens the session once per page load: exchange the fragment token, else verify the stored tab secret. */
export function openSession(): Promise<SessionState> {
  pending ??= start();
  return pending;
}

/** Test hook: forget the shared attempt so the next page load starts fresh. */
export function resetSessionAttempt(): void {
  pending = null;
}
