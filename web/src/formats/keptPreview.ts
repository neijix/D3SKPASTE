import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useSearchParams } from 'react-router';
import { ApiError } from '../api/client';
import { renderKept, type FormatKind, type JiraFormat } from './api';

export type KeptPreview = {
  /** The kept preview's id, or null when the page was opened without one or the preview is not usable. */
  id: string | null;
  /** The section kind that shows the kept preview; null while it is being learned or when there is none. */
  kind: FormatKind | null;
  /** The preview id is unknown or expired: both sections show the sample and the page says so once. */
  expired: boolean;
  /** Any other failure of the call that learns the kind. */
  error: unknown;
  /** A section's render answered PreviewNotFound after the kind was learned: the preview expired meanwhile. */
  markExpired: () => void;
};

/** The `?preview=` id of the current route, or null; follows navigation (links, Back, Forward). */
export function usePreviewId(): string | null {
  const [params] = useSearchParams();
  const id = params.get('preview');
  return id !== null && id !== '' ? id : null;
}

export const isExpired = (error: unknown): boolean => error instanceof ApiError && error.problem.code === 'PreviewNotFound';

/** Learns the kept preview's kind with one render (any draft is accepted); the sections then render it themselves. */
export function useKeptPreview(id: string | null, probe: JiraFormat): KeptPreview {
  const learned = useQuery({
    queryKey: ['kept-preview-kind', id],
    queryFn: () => renderKept(id as string, probe),
    enabled: id !== null,
    retry: false,
    staleTime: Infinity,
  });
  // The id a later render found expired; a different id starts afresh.
  const [lateExpiredId, setLateExpiredId] = useState<string | null>(null);
  const expired = isExpired(learned.error) || (id !== null && lateExpiredId === id);
  return {
    id: expired || learned.isError ? null : id,
    kind: learned.data?.kind ?? null,
    expired,
    error: learned.isError && !expired ? learned.error : null,
    markExpired: () => setLateExpiredId(id),
  };
}
