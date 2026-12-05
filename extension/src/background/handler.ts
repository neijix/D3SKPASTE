// The context-menu click: gather what the click offers, send it once to the app, tell the user the result.
import {
  BRIDGE_VERSION, MAX_REQUEST_BYTES, encodedSize, isBridgeResponse,
  type BridgeClick, type BridgeRequest, type BridgeResponse, type BridgeTableError,
} from '../messages';
import { isInternalMessage, type CaptureRequest } from '../internal';
import { isExactlyGranted, originOf } from './origin';

export const MENU_COPY = 'copy';
export const MENU_PREVIEW = 'preview';

export interface Deps {
  hostName: string;
  /** Granted host patterns, as `chrome.permissions.getAll` lists them. */
  grantedPatterns(): Promise<string[]>;
  /** Asks one frame's content script; rejects when the frame has none. */
  captureFrame(tabId: number, frameId: number, request: CaptureRequest): Promise<unknown>;
  /** One-shot native message; rejects with the browser's reason. */
  sendNative(host: string, message: BridgeRequest): Promise<unknown>;
  notify(tabId: number | undefined, title: string, message: string, isError: boolean): void;
  newRequestId(): string;
}

export interface ClickInfo {
  menuItemId: string | number;
  frameId?: number | undefined;
  frameUrl?: string | undefined;
  selectionText?: string | undefined;
  linkUrl?: string | undefined;
}

export interface ClickTab {
  id?: number | undefined;
  url?: string | undefined;
}

const TITLE = 'D3SKPASTE';

export async function onMenuClick(deps: Deps, info: ClickInfo, tab: ClickTab | undefined): Promise<void> {
  const pageUrl = tab?.url ?? '';
  const tabId = tab?.id;
  const top = originOf(pageUrl);
  const patterns = await deps.grantedPatterns();
  if (top === null || tab?.id === undefined || !isExactlyGranted(patterns, top)) {
    deps.notify(tabId, TITLE, 'This page is not on a server you allowed. Allow it in the D3SKPASTE extension options first.', true);
    return;
  }
  const action = info.menuItemId === MENU_COPY ? 'copy' : info.menuItemId === MENU_PREVIEW ? 'openPreview' : null;
  if (action === null) return;

  const frameId = info.frameId ?? 0;
  const frameOrigin = frameId === 0 ? top : originOf(info.frameUrl);
  const click: BridgeClick = {
    pageUrl,
    selection: info.selectionText ? info.selectionText : null,
    link: info.linkUrl ? info.linkUrl : null,
    table: null,
    tableError: null,
  };
  await fillTable(deps, click, tab.id, frameId, frameOrigin, patterns);
  // The Source row is the tab's top page, whichever frame held the table; a fragment is not part of it.
  if (click.table) click.table = { ...click.table, sourceUrl: withoutFragment(pageUrl) };

  let request: BridgeRequest = { version: BRIDGE_VERSION, action, click };
  if (encodedSize(request) > MAX_REQUEST_BYTES) {
    request = { version: BRIDGE_VERSION, action, click: { ...click, table: null, tableError: { code: 'TableTooLarge', origin: frameOrigin } } };
  }
  await deliver(deps, tabId, request);
}

function withoutFragment(url: string): string | null {
  try {
    const u = new URL(url);
    u.hash = '';
    return u.href;
  } catch {
    return null;
  }
}

async function fillTable(
  deps: Deps, click: BridgeClick, tabId: number, frameId: number, frameOrigin: string | null, patterns: string[],
): Promise<void> {
  const notReadable: BridgeTableError = { code: 'FrameNotReadable', origin: frameOrigin };
  if (frameOrigin === null || !isExactlyGranted(patterns, frameOrigin)) {
    click.tableError = notReadable;
    return;
  }
  const request: CaptureRequest = { type: 'capture-request', requestId: deps.newRequestId() };
  let answer: unknown;
  try {
    answer = await deps.captureFrame(tabId, frameId, request);
  } catch {
    click.tableError = notReadable;
    return;
  }
  // The answer must come from this request and the origin asked; anything else is no answer.
  if (!isInternalMessage(answer) || answer.type !== 'capture-answer' || answer.requestId !== request.requestId
    || answer.origin !== frameOrigin || !answer.rightClicked) {
    click.tableError = notReadable;
    return;
  }
  if (answer.table) click.table = answer.table;
  else click.tableError = answer.error ?? { code: 'NoTable', origin: frameOrigin };
}

async function deliver(deps: Deps, tabId: number | undefined, request: BridgeRequest): Promise<void> {
  let response: unknown;
  try {
    response = await deps.sendNative(deps.hostName, request);
  } catch (e) {
    const reason = e instanceof Error ? e.message : String(e);
    if (/not found/i.test(reason)) {
      deps.notify(tabId, TITLE, 'The D3SKPASTE connector is not installed for this browser. Run the D3SKPASTE installer or start the app once, then try again.', true);
    } else {
      deps.notify(tabId, TITLE, `D3SKPASTE could not be started (${reason}). Start it from the Start menu or the Applications folder, then try again.`, true);
    }
    return;
  }
  if (!isBridgeResponse(response)) {
    deps.notify(tabId, TITLE, 'D3SKPASTE sent an answer this extension cannot read. Update both to the same version.', true);
    return;
  }
  report(deps, tabId, request.action, response);
}

function report(deps: Deps, tabId: number | undefined, action: string, r: BridgeResponse): void {
  if (!r.ok) {
    const e = r.error;
    deps.notify(tabId, TITLE, [e?.message, e?.action].filter(Boolean).join(' '), true);
    return;
  }
  if (action === 'openPreview') {
    deps.notify(tabId, TITLE, 'Preview opened in your browser.', false);
    return;
  }
  const shown = typeof r.shown === 'number' ? ` (${r.shown} shown)` : '';
  deps.notify(tabId, TITLE, ['Copied to the clipboard' + shown + '.', r.cutNote].filter(Boolean).join(' '), false);
}
