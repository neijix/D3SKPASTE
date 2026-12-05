// Background service worker: the D3SKPASTE submenu, offered only on a granted top page, and delivery.
import { MENU_COPY, MENU_PREVIEW, onMenuClick, type Deps } from './handler';
import { isExactlyGranted, originOf } from './origin';
import { showToast } from './toast';
import { nativeHostName } from './host';
import { chromeDeps, reconcile } from '../origins';
import { isInternalMessage } from '../internal';
import { BRIDGE_VERSION, isBridgeResponse } from '../messages';
import type { BridgeRequest } from '../messages';
import type { CaptureRequest } from '../internal';

const ROOT = 'd3skpaste';


const deps: Deps = {
  get hostName() {
    return nativeHostName();
  },
  grantedPatterns: async () => (await chrome.permissions.getAll()).origins ?? [],
  captureFrame: (tabId, frameId, request: CaptureRequest) => chrome.tabs.sendMessage(tabId, request, { frameId }),
  sendNative: (host, message: BridgeRequest) => chrome.runtime.sendNativeMessage(host, message),
  notify: (tabId, title, message, isError) => {
    if (tabId === undefined) return;
    // Only the top frame of a tab on a granted origin accepts it; elsewhere the call just fails.
    chrome.scripting.executeScript({ target: { tabId }, func: showToast, args: [title, message, isError] }).catch(() => undefined);
  },
  newRequestId: () => crypto.randomUUID(),
};

function createMenu(): void {
  chrome.contextMenus.removeAll(() => {
    // Hidden until a tab on a granted origin is active.
    const contexts: ['page', ...('page' | 'frame' | 'selection' | 'link' | 'image')[]] = ['page', 'frame', 'selection', 'link', 'image'];
    chrome.contextMenus.create({ id: ROOT, title: 'D3SKPASTE', contexts, visible: false });
    chrome.contextMenus.create({ id: MENU_COPY, parentId: ROOT, title: 'Copy now', contexts });
    chrome.contextMenus.create({ id: MENU_PREVIEW, parentId: ROOT, title: 'Open preview', contexts });
  });
}

/** Judged on the tab's top page, never a frame's document URL. */
async function refreshVisibility(tabId?: number): Promise<void> {
  const [active] = tabId === undefined ? await chrome.tabs.query({ active: true, lastFocusedWindow: true }) : [await chrome.tabs.get(tabId)];
  const origin = originOf(active?.url);
  const granted = isExactlyGranted(await deps.grantedPatterns(), origin);
  await chrome.contextMenus.update(ROOT, { visible: granted });
}

const refresh = (tabId?: number): void => {
  refreshVisibility(tabId).catch(() => undefined);
};

chrome.runtime.onInstalled.addListener(createMenu);
chrome.runtime.onStartup.addListener(createMenu);
chrome.tabs.onActivated.addListener((i) => refresh(i.tabId));
chrome.tabs.onUpdated.addListener((id, change, tab) => {
  if ((change.url !== undefined || change.status === 'complete') && tab.active) refresh(id);
});
chrome.windows.onFocusChanged.addListener(() => refresh());
chrome.permissions.onAdded.addListener(() => refresh());
chrome.permissions.onRemoved.addListener(() => refresh());

chrome.contextMenus.onClicked.addListener((info, tab) => {
  void onMenuClick(deps, info, tab);
});

/** Asks the app for its configured origins and drops grants and scripts of the removed servers. */
async function syncOrigins(): Promise<void> {
  const response: unknown = await chrome.runtime.sendNativeMessage(nativeHostName(), { version: BRIDGE_VERSION, action: 'origins' });
  if (isBridgeResponse(response) && response.ok && Array.isArray(response.origins)) {
    await reconcile(response.origins, chromeDeps());
    refresh();
  }
}

const sync = (): void => {
  syncOrigins().catch(() => undefined); // app or host missing: the next click says so
};
chrome.runtime.onInstalled.addListener(sync);
chrome.runtime.onStartup.addListener(sync);

// Only this extension's own pages (options) may report a change of origins.
chrome.runtime.onMessage.addListener((message: unknown, sender) => {
  // A content script carries the same id but a page url: only an extension page passes.
  if (sender.id !== chrome.runtime.id || !sender.url?.startsWith(chrome.runtime.getURL('')) || !isInternalMessage(message) || message.type !== 'origins-changed') return;
  reconcile(message.origins, chromeDeps()).then(() => refresh()).catch(() => undefined);
});
