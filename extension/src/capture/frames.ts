// Row 43: what each frame's content script does: remember the last right-click, answer the background.
import { isInternalMessage, type CaptureAnswer } from '../internal';
import { captureTable } from './table';

export interface Sender {
  id?: string | undefined;
  tab?: unknown;
}

type Respond = (message: unknown, sender: Sender, sendResponse: (answer: CaptureAnswer) => void) => boolean;

const inTable = (el: Element): boolean => el.closest('table') !== null;

/**
 * The element a right-click is about. The innermost one can sit in a shadow root inside a cell (a lozenge, an
 * avatar), where `closest('table')` stops at the root: the first element of the composed path that is in a table
 * wins. An overlay above the table (a dashboard drag layer, a tooltip) can take the click: then the elements
 * stacked under the same point are tried. Otherwise the innermost element, which reads as "no table".
 */
export function rightClickTarget(e: MouseEvent, doc: Document): Element | null {
  const path = e.composedPath().filter((n): n is Element => n instanceof Element);
  const hit = path.find(inTable);
  if (hit) return hit;
  const under = typeof doc.elementsFromPoint === 'function' ? doc.elementsFromPoint(e.clientX, e.clientY) : [];
  return under.find(inTable) ?? path[0] ?? (e.target instanceof Element ? e.target : null);
}

/** Remembers the element of the last right-click in this document; the getter gives null once it left the page. */
export function trackRightClick(doc: Document): () => Element | null {
  let last: Element | null = null;
  doc.addEventListener('contextmenu', (e) => {
    last = rightClickTarget(e, doc);
  }, true);
  return () => (last?.isConnected ? last : null);
}

/**
 * The listener for `capture-request`. It answers only the extension's own background (this
 * extension's id, no tab); every other sender or message gets no answer at all.
 */
export function createResponder(extensionId: string, rightClicked: () => Element | null, win: Window): Respond {
  return (message, sender, sendResponse) => {
    if (sender.id !== extensionId || sender.tab !== undefined) return false;
    if (!isInternalMessage(message) || message.type !== 'capture-request') return false;
    const target = rightClicked();
    const base = { type: 'capture-answer' as const, requestId: message.requestId, origin: win.location.origin };
    if (target === null) {
      sendResponse({ ...base, rightClicked: false, table: null, error: null });
      return false;
    }
    captureTable(target, win).then(
      (r) => sendResponse({ ...base, rightClicked: true, table: r.table, error: r.error }),
      () => sendResponse({ ...base, rightClicked: true, table: null, error: { code: 'FrameNotReadable', origin: base.origin } }),
    );
    return true;
  };
}

export function installCapture(): void {
  const last = trackRightClick(document);
  chrome.runtime.onMessage.addListener(createResponder(chrome.runtime.id, last, window));
}
