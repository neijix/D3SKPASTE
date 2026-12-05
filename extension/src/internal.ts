// Messages inside the extension (background, content scripts, options page); they never reach the app.
import type { BridgeTableError, CapturedTable } from './messages';

/** The background asks every granted frame what is under the last right-click. */
export interface CaptureRequest {
  type: 'capture-request';
  requestId: string;
}

/** One frame's answer: whether it holds the right-clicked element, and its table or why there is none. */
export interface CaptureAnswer {
  type: 'capture-answer';
  requestId: string;
  origin: string;
  rightClicked: boolean;
  table: CapturedTable | null;
  error: BridgeTableError | null;
}

/** The frame the background picked for a request. */
export interface FrameChoice {
  type: 'frame-choice';
  requestId: string;
  frameId: number;
  origin: string;
}

/** The options page asks for one exact origin, on a click. */
export interface GrantOrigin {
  type: 'grant-origin';
  origin: string;
}

export interface GrantResult {
  type: 'grant-result';
  origin: string;
  granted: boolean;
}

/** The app's configured origins changed: grants and content scripts of removed servers are dropped. */
export interface OriginsChanged {
  type: 'origins-changed';
  origins: string[];
}

export type InternalMessage = CaptureRequest | CaptureAnswer | FrameChoice | GrantOrigin | GrantResult | OriginsChanged;

const isObject = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null && !Array.isArray(v);
const isString = (v: unknown): v is string => typeof v === 'string';

export function isInternalMessage(v: unknown): v is InternalMessage {
  if (!isObject(v)) return false;
  switch (v['type']) {
    case 'capture-request':
      return isString(v['requestId']);
    case 'capture-answer':
      return isString(v['requestId']) && isString(v['origin']) && typeof v['rightClicked'] === 'boolean';
    case 'frame-choice':
      return isString(v['requestId']) && typeof v['frameId'] === 'number' && isString(v['origin']);
    case 'grant-origin':
      return isString(v['origin']);
    case 'grant-result':
      return isString(v['origin']) && typeof v['granted'] === 'boolean';
    case 'origins-changed':
      return Array.isArray(v['origins']) && v['origins'].every(isString);
    default:
      return false;
  }
}
