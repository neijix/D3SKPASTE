import { readdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import {
  BRIDGE_ACTIONS,
  BRIDGE_VERSION,
  MAX_ANSWER_BYTES,
  MAX_CAPTURED_ROWS,
  MAX_REQUEST_BYTES,
  encodedSize,
  isBridgeRequest,
  isBridgeResponse,
} from './messages';
import { isInternalMessage } from './internal';

// Vitest runs in extension/; jsdom replaces the URL class, so the path comes from the working directory.
const root = `${resolve(process.cwd(), '../tests/fixtures/bridge')}/`;
const read = (sub: string): [string, unknown][] =>
  readdirSync(`${root}${sub}`)
    .filter((f) => f.endsWith('.json'))
    .map((f) => [f, JSON.parse(readFileSync(`${root}${sub}/${f}`, 'utf8')) as unknown]);

describe('bridge fixtures shared with the C# tests', () => {
  it('has a fixture directory per kind, none empty', () => {
    for (const sub of ['requests', 'responses', 'errors', 'internal']) expect(read(sub).length).toBeGreaterThan(0);
  });

  it.each(read('requests'))('request %s is a bridge request', (_f, json) => {
    expect(isBridgeRequest(json)).toBe(true);
  });

  it.each(read('responses'))('response %s is a bridge response', (_f, json) => {
    expect(isBridgeResponse(json)).toBe(true);
  });

  it.each(read('errors'))('error %s is a failed response with its code, message and action', (f, json) => {
    expect(isBridgeResponse(json)).toBe(true);
    const r = json as { ok: boolean; error: { code: string; message: string; action: string } };
    expect(r.ok).toBe(false);
    expect(`${r.error.code}.json`).toBe(f);
    expect(r.error.message.length).toBeGreaterThan(0);
    expect(r.error.action.length).toBeGreaterThan(0);
  });

  it.each(read('internal'))('internal message %s is recognized', (_f, json) => {
    expect(isInternalMessage(json)).toBe(true);
  });

  it('has a request fixture for every action', () => {
    const seen = new Set(read('requests').map(([, j]) => (j as { action: string }).action));
    for (const action of BRIDGE_ACTIONS) expect(seen).toContain(action);
  });

  it('keeps the limits of Constants.cs', () => {
    const limits = JSON.parse(readFileSync(`${root}limits.json`, 'utf8')) as Record<string, number>;
    expect(limits).toMatchObject({
      version: BRIDGE_VERSION,
      maxRequestBytes: MAX_REQUEST_BYTES,
      maxAnswerBytes: MAX_ANSWER_BYTES,
      maxCapturedRows: MAX_CAPTURED_ROWS,
    });
  });
});

describe('guards', () => {
  it('refuse shapes that are not messages', () => {
    for (const bad of [null, 1, 'x', [], {}, { version: 1 }, { version: '1', action: 'status' }, { version: 1, action: 3 }]) {
      expect(isBridgeRequest(bad)).toBe(false);
    }
    for (const bad of [null, {}, { version: 1, ok: 'yes' }, { version: 1, ok: false }, { version: 1, ok: false, error: { code: 'X' } }]) {
      expect(isBridgeResponse(bad)).toBe(false);
    }
    for (const bad of [null, {}, { type: 'nope' }, { type: 'capture-request' }, { type: 'grant-origin', origin: 5 }]) {
      expect(isInternalMessage(bad)).toBe(false);
    }
  });

  it('accept an unknown version and action: the app refuses them with its own message', () => {
    expect(isBridgeRequest({ version: 99, action: 'paste' })).toBe(true);
  });

  it('measures a message in UTF-8 bytes', () => {
    expect(encodedSize({ a: 'é' })).toBe(new TextEncoder().encode('{"a":"é"}').length);
  });
});
