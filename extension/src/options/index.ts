// Options page entry (row 39). The page logic is in page.ts.
import { BRIDGE_VERSION, isBridgeResponse } from '../messages';
import { nativeHostName } from '../background/host';
import { chromeDeps } from '../origins/grants';
import { renderOptions } from './page';

async function loadOrigins(): Promise<string[]> {
  const host = nativeHostName();
  let answer: unknown;
  try {
    answer = await chrome.runtime.sendNativeMessage(host, { version: BRIDGE_VERSION, action: 'origins' });
  } catch {
    throw new Error('D3SKPASTE could not be reached. Start the app, then reopen this page.');
  }
  if (!isBridgeResponse(answer)) throw new Error('D3SKPASTE gave an answer this extension does not understand.');
  if (!answer.ok) throw new Error(answer.error?.message ?? 'D3SKPASTE refused the request.');
  return answer.origins ?? [];
}

const root = typeof document === 'undefined' ? null : document.getElementById('app');
if (root !== null && typeof chrome !== 'undefined' && chrome.runtime?.id) {
  void renderOptions(root, { ...chromeDeps(), loadOrigins });
}
