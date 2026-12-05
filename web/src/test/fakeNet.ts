// Importing this module first makes fetch a fixed delegate to `net.fetch`: the typed client captures the global
// Request and fetch when it is created (at import time), so a test swaps `net.fetch` instead of the global.
// Node's Request refuses a relative URL (a browser resolves it against the page); do the same here.
export const net: { fetch: (request: Request) => Promise<Response> } = {
  fetch: () => Promise.reject(new Error('no fetch expected')),
};
globalThis.fetch = ((request: Request) => net.fetch(request)) as typeof fetch;
const NativeRequest = globalThis.Request;
globalThis.Request = class extends NativeRequest {
  constructor(input: RequestInfo | URL, init?: RequestInit) {
    super(typeof input === 'string' ? new URL(input, 'http://localhost/').href : input, init);
  }
};
