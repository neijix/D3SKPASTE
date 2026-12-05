import { describe, expect, it, vi } from 'vitest';
import { onMenuClick, type Deps } from './handler';
import { isExactlyGranted, originOf } from './origin';
import { BRIDGE_VERSION, MAX_REQUEST_BYTES, type BridgeRequest, type CapturedTable } from '../messages';

const TOP = 'https://jira.example.com';
const PAGE = `${TOP}/jira/secure/Dashboard.jspa`;
const GADGETS = 'https://gadgets.example.net';
const table: CapturedTable = {
  title: 'Sprint',
  sourceUrl: PAGE,
  rows: [{ cells: [{ runs: [{ kind: 'Text', text: 'Key' }], isHeader: true, progress: null, colSpan: 1, rowSpan: 1 }] }],
};

function makeDeps(over: Partial<Deps> = {}) {
  const sent: BridgeRequest[] = [];
  const notes: { title: string; message: string; error: boolean }[] = [];
  const deps: Deps = {
    hostName: 'io.d3skpaste.host.dev',
    grantedPatterns: async () => [`${TOP}/*`],
    captureFrame: async (_tab, _frame, req) => ({
      type: 'capture-answer', requestId: req.requestId, origin: TOP, rightClicked: true, table, error: null,
    }),
    sendNative: async (_host, msg) => {
      sent.push(msg);
      return { version: 1, ok: true, shown: 3 };
    },
    notify: (_tab, title, message, error) => notes.push({ title, message, error }),
    newRequestId: () => 'r1',
    ...over,
  };
  return { deps, sent, notes };
}
const tab = { id: 7, url: PAGE };

describe('origins', () => {
  it('keeps the port and drops the default one', () => {
    expect(originOf('https://a.example.com:443/x')).toBe('https://a.example.com');
    expect(originOf('http://a.example.com:8080/x')).toBe('http://a.example.com:8080');
    expect(originOf('chrome://settings')).toBeNull();
  });
  it('matches only the exact pattern', () => {
    expect(isExactlyGranted([`${TOP}/*`], TOP)).toBe(true);
    expect(isExactlyGranted(['https://*/*', 'https://*.example.com/*'], TOP)).toBe(false);
    expect(isExactlyGranted(['https://jira.example.com:8443/*'], TOP)).toBe(false);
    expect(isExactlyGranted(['https://jira.example.com/*'], 'https://jira.example.com:8443')).toBe(false);
  });
});

describe('menu click, request', () => {
  it('Copy now sends selection, link and table unjudged with the page url', async () => {
    const { deps, sent, notes } = makeDeps();
    await onMenuClick(deps, { menuItemId: 'copy', frameId: 0, frameUrl: PAGE, selectionText: 'ABC-1', linkUrl: `${TOP}/browse/ABC-2` }, tab);
    expect(sent).toHaveLength(1);
    expect(sent[0]).toEqual({
      version: BRIDGE_VERSION, action: 'copy',
      click: { pageUrl: PAGE, selection: 'ABC-1', link: `${TOP}/browse/ABC-2`, table, tableError: null },
    });
    expect(notes[0]?.error).toBe(false);
  });

  it('Open preview sends openPreview', async () => {
    const { deps, sent } = makeDeps();
    await onMenuClick(deps, { menuItemId: 'preview', frameId: 0, frameUrl: PAGE }, tab);
    expect(sent[0]?.action).toBe('openPreview');
  });

  it('a top page that is not granted sends nothing and says so', async () => {
    const { deps, sent, notes } = makeDeps({ grantedPatterns: async () => ['https://*/*'] });
    await onMenuClick(deps, { menuItemId: 'copy', frameId: 0, frameUrl: PAGE }, tab);
    expect(sent).toHaveLength(0);
    expect(notes[0]?.error).toBe(true);
  });

  it('a clicked frame without access gives the frame-not-readable error with its origin, no table asked', async () => {
    const capture = vi.fn();
    const { deps, sent } = makeDeps({ captureFrame: capture });
    await onMenuClick(deps, { menuItemId: 'copy', frameId: 3, frameUrl: `${GADGETS}/g`, selectionText: 'x' }, tab);
    expect(capture).not.toHaveBeenCalled();
    expect(sent[0]?.click).toMatchObject({ selection: 'x', table: null, tableError: { code: 'FrameNotReadable', origin: GADGETS } });
  });

});

describe('menu click, capture', () => {
  it('a granted frame that answers with an error passes it on', async () => {
    const { deps, sent } = makeDeps({
      captureFrame: async (_t, _f, r) => ({ type: 'capture-answer', requestId: r.requestId, origin: TOP, rightClicked: true, table: null, error: { code: 'NoTable', origin: TOP } }),
    });
    await onMenuClick(deps, { menuItemId: 'copy', frameId: 0, frameUrl: PAGE }, tab);
    expect(sent[0]?.click?.tableError).toEqual({ code: 'NoTable', origin: TOP });
  });

  it('refuses an answer from another origin or request, and a missing content script', async () => {
    for (const answer of [
      { type: 'capture-answer', requestId: 'r1', origin: GADGETS, rightClicked: true, table, error: null },
      { type: 'capture-answer', requestId: 'other', origin: TOP, rightClicked: true, table, error: null },
      { type: 'capture-answer', requestId: 'r1', origin: TOP, rightClicked: false, table: null, error: null },
      'garbage',
    ]) {
      const { deps, sent } = makeDeps({ captureFrame: async () => answer });
      await onMenuClick(deps, { menuItemId: 'copy', frameId: 0, frameUrl: PAGE }, tab);
      expect(sent[0]?.click?.table).toBeNull();
      expect(sent[0]?.click?.tableError?.origin).toBe(TOP);
    }
    const { deps, sent } = makeDeps({ captureFrame: async () => { throw new Error('no receiver'); } });
    await onMenuClick(deps, { menuItemId: 'copy', frameId: 0, frameUrl: PAGE }, tab);
    expect(sent[0]?.click?.tableError).toEqual({ code: 'FrameNotReadable', origin: TOP });
  });

});

describe('menu click, source', () => {
  it('sets the Source row from the tab page, without fragment, for a cross-origin frame', async () => {
    const framed: CapturedTable = { ...table, sourceUrl: null };
    const { deps, sent } = makeDeps({
      grantedPatterns: async () => [`${TOP}/*`, `${GADGETS}/*`],
      captureFrame: async (_t, _f, r) => ({ type: 'capture-answer', requestId: r.requestId, origin: GADGETS, rightClicked: true, table: framed, error: null }),
    });
    await onMenuClick(deps, { menuItemId: 'copy', frameId: 3, frameUrl: `${GADGETS}/g/1` }, { id: 7, url: `${PAGE}#tab=2` });
    expect(sent[0]?.click?.table?.sourceUrl).toBe(PAGE);
  });
});

describe('menu click, limits and delivery', () => {
  it('a request over the limit loses its table, keeps selection and link', async () => {
    const big: CapturedTable = { ...table, title: 'x'.repeat(MAX_REQUEST_BYTES) };
    const { deps, sent } = makeDeps({
      captureFrame: async (_t, _f, r) => ({ type: 'capture-answer', requestId: r.requestId, origin: TOP, rightClicked: true, table: big, error: null }),
    });
    await onMenuClick(deps, { menuItemId: 'copy', frameId: 0, frameUrl: PAGE, selectionText: 's', linkUrl: `${TOP}/l` }, tab);
    expect(sent[0]?.click).toMatchObject({ selection: 's', link: `${TOP}/l`, table: null, tableError: { code: 'TableTooLarge', origin: TOP } });
  });

  it('shows the app error with its action, and the cut note on success', async () => {
    const err = { version: 1, ok: false, error: { code: 'UnknownServer', message: 'No such server.', action: 'Add it in settings.' } };
    let r = makeDeps({ sendNative: async () => err });
    await onMenuClick(r.deps, { menuItemId: 'copy', frameId: 0, frameUrl: PAGE }, tab);
    expect(r.notes[0]).toMatchObject({ error: true });
    expect(r.notes[0]?.message).toContain('No such server.');
    expect(r.notes[0]?.message).toContain('Add it in settings.');
    r = makeDeps({ sendNative: async () => ({ version: 1, ok: true, shown: 500, cutNote: 'First 500 issues shown.' }) });
    await onMenuClick(r.deps, { menuItemId: 'copy', frameId: 0, frameUrl: PAGE }, tab);
    expect(r.notes[0]?.message).toContain('First 500 issues shown.');
  });

  it('host missing, app not startable and a bad answer are each said', async () => {
    const msgs: string[] = [];
    for (const f of [
      async () => { throw new Error('Specified native messaging host not found.'); },
      async () => { throw new Error('Native host has exited.'); },
      async () => ({ nonsense: true }),
    ]) {
      const { deps, notes } = makeDeps({ sendNative: f });
      await onMenuClick(deps, { menuItemId: 'copy', frameId: 0, frameUrl: PAGE }, tab);
      expect(notes[0]?.error).toBe(true);
      msgs.push(notes[0]?.message ?? '');
    }
    expect(msgs[0]).toMatch(/not installed|host/i);
    expect(msgs[1]).toMatch(/start/i);
    expect(new Set(msgs).size).toBe(3);
  });
});
