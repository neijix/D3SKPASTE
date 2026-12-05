// The bridge between the extension and the app: what one native message carries. The shapes are
// pinned by tests/fixtures/bridge/**, which the C# tests (BridgeContractTests) read too.

export const BRIDGE_VERSION = 1;

/** Equal to Constants.MaxBrowserRequestBytes, Constants.MaxBrowserAnswerBytes and Constants.MaxCapturedRows (a test pins it). */
export const MAX_REQUEST_BYTES = 1024 * 1024;
export const MAX_ANSWER_BYTES = 256 * 1024;
export const MAX_CAPTURED_ROWS = 500;

export const BRIDGE_ACTIONS = ['status', 'origins', 'copy', 'openPreview', 'quit'] as const;
export type BridgeAction = (typeof BRIDGE_ACTIONS)[number];

export type RunKind = 'Text' | 'Link' | 'Image';

export interface CellRun {
  kind: RunKind;
  text: string;
  href?: string | null;
  imageData?: string | null;
}

export interface TableCell {
  runs: CellRun[];
  isHeader: boolean;
  progress: number | null;
  colSpan: number;
  rowSpan: number;
}

export interface TableRow {
  cells: TableCell[];
}

export interface CapturedTable {
  title: string | null;
  sourceUrl: string | null;
  rows: TableRow[];
}

/** Why a frame gave no table. */
export type TableErrorCode = 'FrameNotReadable' | 'TableTooLarge' | 'NoTable';

export interface BridgeTableError {
  code: TableErrorCode;
  origin: string | null;
}

/** What the click offers, unjudged: the app decides (selection, then link, then table). */
export interface BridgeClick {
  pageUrl: string;
  selection: string | null;
  link: string | null;
  table: CapturedTable | null;
  tableError: BridgeTableError | null;
}

export interface BridgeRequest {
  version: number;
  action: string;
  click?: BridgeClick | null;
}

export interface BridgeError {
  code: string;
  message: string;
  action: string;
}

export interface BridgeResponse {
  version: number;
  ok: boolean;
  error?: BridgeError | null;
  status?: { identity: string; appVersion: string } | null;
  origins?: string[] | null;
  shown?: number | null;
  cutNote?: string | null;
}

const isObject = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null && !Array.isArray(v);

/** Shape only: an unknown version or action is the app's to refuse, with its own message. */
export function isBridgeRequest(v: unknown): v is BridgeRequest {
  return isObject(v) && typeof v['version'] === 'number' && typeof v['action'] === 'string';
}

export function isBridgeResponse(v: unknown): v is BridgeResponse {
  if (!isObject(v) || typeof v['version'] !== 'number' || typeof v['ok'] !== 'boolean') return false;
  if (v['ok']) return true;
  const e = v['error'];
  return isObject(e) && typeof e['code'] === 'string' && typeof e['message'] === 'string' && typeof e['action'] === 'string';
}

/** Size of a message as the native channel sends it: UTF-8 bytes of its JSON. */
export function encodedSize(message: unknown): number {
  return new TextEncoder().encode(JSON.stringify(message)).length;
}
