import { useEffect, useRef, useState } from 'react';
import { api, unwrap } from '../api/client';
import type { CopyEntry, CopyState, PreviewItem, PreviewState } from './types';

/** The page's state: the pasted input or a stored preview (`id`), and Copy. Only the newest request may change it. */
export function usePreview(openedId: string | null) {
  const [state, setState] = useState<PreviewState>(openedId ? { kind: 'loading' } : { kind: 'empty' });
  const [entry, setEntry] = useState<CopyEntry | null>(null);
  const latest = useRef(0);

  // Back to a bare /preview: the stored preview is gone, not left on screen (adjusted during render, as React advises).
  const [seenId, setSeenId] = useState(openedId);
  if (seenId !== openedId) {
    setSeenId(openedId);
    if (!openedId) setState({ kind: 'empty' });
  }

  // An older answer arriving late is dropped: every request takes a ticket from the same counter.
  function settle(ticket: number, load: Promise<PreviewItem>) {
    load.then(
      (item) => {
        if (ticket === latest.current) setState({ kind: 'ready', item });
      },
      (error: unknown) => {
        if (ticket === latest.current) setState({ kind: 'error', error });
      },
    );
  }

  // The initial state is already "loading" when an id is given, so the effect only sets state after the answer.
  useEffect(() => {
    if (!openedId) return;
    const ticket = ++latest.current;
    const load = api.GET('/api/previews/{id}', { params: { path: { id: openedId } } }).then((r) => unwrap(r));
    settle(ticket, load);
    return () => {
      // A plain counter, not a DOM node: bumping it drops this answer.
      // eslint-disable-next-line react-hooks/exhaustive-deps
      latest.current++;
    };
  }, [openedId]);

  function show(input: string) {
    const ticket = ++latest.current;
    setState({ kind: 'loading' });
    setEntry(null);
    settle(
      ticket,
      api.POST('/api/previews', { body: { input } }).then((r) => unwrap(r)),
    );
  }

  async function copyResult(id: string) {
    const put = (state: CopyState) => setEntry({ id, state });
    put({ kind: 'copying' });
    try {
      const done = unwrap(await api.POST('/api/previews/{id}/copy', { params: { path: { id } } }));
      put({ kind: 'done', shown: done.shown });
    } catch (error) {
      put({ kind: 'error', error });
    }
  }

  // A copy result belongs to the preview it was made for: another preview on screen shows none.
  const shownId = state.kind === 'ready' ? state.item.id : null;
  const copy: CopyState = entry !== null && entry.id === shownId ? entry.state : { kind: 'idle' };

  return { state, copy, show, copyResult };
}
