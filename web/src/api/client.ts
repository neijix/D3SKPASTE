import createClient, { type Middleware } from 'openapi-fetch';
import type { components, paths } from './schema';

export type ApiProblem = components['schemas']['ApiProblem'];

/** Header of the per-tab secret; the server names the same one (ApiHeaders.TabSecret). */
export const TAB_SECRET_HEADER = 'X-D3skPaste-Tab';

const TAB_SECRET_KEY = 'd3skpaste.tab-secret';

// The secret lives in this tab only: sessionStorage survives a reload and is never shared with other tabs.
export function readTabSecret(): string | null {
  try {
    return window.sessionStorage.getItem(TAB_SECRET_KEY);
  } catch {
    return null;
  }
}

export function storeTabSecret(secret: string): void {
  window.sessionStorage.setItem(TAB_SECRET_KEY, secret);
}

export function clearTabSecret(): void {
  try {
    window.sessionStorage.removeItem(TAB_SECRET_KEY);
  } catch {
    // Storage is unavailable: there is nothing to clear.
  }
}

const signedOutListeners = new Set<() => void>();

/** Calls the listener when the server says the session is gone (401); returns the unsubscribe function. */
export function onSignedOut(listener: () => void): () => void {
  signedOutListeners.add(listener);
  return () => {
    signedOutListeners.delete(listener);
  };
}

/** A typed API error: the body of an `application/problem+json` answer, or a stand-in when there is none. */
export class ApiError extends Error {
  readonly problem: ApiProblem;

  constructor(problem: ApiProblem) {
    super(problem.message);
    this.name = 'ApiError';
    this.problem = problem;
  }
}

function isApiProblem(value: unknown): value is ApiProblem {
  if (typeof value !== 'object' || value === null) return false;
  const v = value as Record<string, unknown>;
  return typeof v['code'] === 'string' && typeof v['message'] === 'string' && typeof v['action'] === 'string';
}

function problemOf(error: unknown, status: number): ApiProblem {
  if (isApiProblem(error)) return error;
  return {
    status,
    title: 'Internal',
    code: 'Internal',
    message: 'Something went wrong.',
    action: 'Try again; if it keeps failing, restart the app.',
  };
}

const session: Middleware = {
  onRequest({ request }) {
    const secret = readTabSecret();
    if (secret !== null) request.headers.set(TAB_SECRET_HEADER, secret);
    return request;
  },
  onResponse({ response }) {
    if (response.status === 401) signedOutListeners.forEach((listener) => listener());
    return undefined;
  },
};

/** The typed client: same origin, the session cookie rides along, the tab secret is added to every call. */
export const api = createClient<paths>({ baseUrl: '', credentials: 'same-origin' });
api.use(session);

/** The data of a call, or an ApiError carrying the typed problem. */
export function unwrap<T>(result: { data?: T; error?: unknown; response: Response }): T {
  if (result.error !== undefined || result.data === undefined) {
    throw new ApiError(problemOf(result.error, result.response.status));
  }
  return result.data;
}

/** A call that answers with no body (204): resolves, or throws an ApiError. */
export function unwrapEmpty(result: { error?: unknown; response: Response }): void {
  if (result.error !== undefined) throw new ApiError(problemOf(result.error, result.response.status));
}
