// Row 43: what each frame's content script does: remember the last right-click, answer the background.
import { isInternalMessage, type CaptureAnswer } from '../internal';
import { captureTable } from './table';

export interface Sender {
  id?: string | undefined;
  tab?: unknown;
}

type Respond = (message: unknown, sender: Sender, sendResponse: (answer: CaptureAnswer) => void) => boolean;

/** Remembers the element of the last right-click in this document; the getter gives null once it left the page. */
export function trackRightClick(doc: Document): () => Element | null {
  let last: Element | null = null;
  doc.addEventListener('contextmenu', (e) => {
    const first = e.composedPath()[0];
    last = first instanceof Element ? first : e.target instanceof Element ? e.target : null;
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
