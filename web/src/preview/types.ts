import type { components } from '../api/schema';

export type RenderedResult = components['schemas']['RenderedResult'];
export type PreviewItem = components['schemas']['PreviewItem'];

export type PreviewState =
  { kind: 'empty' } | { kind: 'loading' } | { kind: 'error'; error: unknown } | { kind: 'ready'; item: PreviewItem };

export type CopyState =
  { kind: 'idle' } | { kind: 'copying' } | { kind: 'done'; shown: number } | { kind: 'error'; error: unknown };

/** A copy outcome tagged with the preview it was made for. */
export type CopyEntry = { id: string; state: CopyState };

export function countLabel(shown: number): string {
  return shown === 1 ? '1 issue' : `${shown} issues`;
}
