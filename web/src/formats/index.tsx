import { QueryClient, QueryClientProvider, useMutation, useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { ApiError } from '../api/client';
import { ErrorNotice } from '../components/ErrorNotice';
import { Loading } from '../components/Loading';
import {
  readFieldDefinitions,
  readFormats,
  renderKept,
  renderSample,
  resetFormat,
  saveFormats,
  type FieldDefinition,
  type FormatKind,
  type FormatSet,
  type FormatsState,
  type JiraFormat,
  type RenderedResult,
} from './api';
import { errorsByPath } from './fieldErrors';
import { FormatEditor } from './FormatEditor';
import { isExpired, usePreviewId, useKeptPreview } from './keptPreview';
import { Preview } from './Preview';
import './formats.css';

const PREVIEW_DELAY_MS = 250;

function useDebounced<T>(value: T, delay: number): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delay);
    return () => window.clearTimeout(timer);
  }, [value, delay]);
  return debounced;
}

type SectionProps = {
  kind: FormatKind;
  title: string;
  format: JiraFormat;
  definitions: readonly FieldDefinition[];
  saveErrors: ReadonlyMap<string, string>;
  onChange: (next: JiraFormat) => void;
  onReset: () => void;
  busy: boolean;
  keptId: string | null;
  onExpired: () => void;
};

function FormatSection({ kind, title, format, definitions, saveErrors, onChange, onReset, busy, keptId, onExpired }: SectionProps) {
  const debounced = useDebounced(format, PREVIEW_DELAY_MS);
  const sample = useQuery({
    queryKey: ['format-sample', kind, keptId, debounced],
    queryFn: () => (keptId === null ? renderSample(debounced) : renderKept(keptId, debounced).then((r) => r.result)),
    // Keep the previous result across draft edits, never across a change of the kept id (it would be the other source's HTML).
    placeholderData: (previous, previousQuery) => (previousQuery?.queryKey[2] === keptId ? previous : undefined),
    retry: false,
    staleTime: Infinity,
  });
  // The last good result stays on screen while the draft is invalid (set during render: the documented pattern).
  const [lastGood, setLastGood] = useState<{ keptId: string | null; result: RenderedResult } | undefined>(undefined);
  if (sample.data !== undefined && sample.data !== lastGood?.result) setLastGood({ keptId, result: sample.data });
  const shown = sample.data ?? (lastGood?.keptId === keptId ? lastGood.result : undefined);
  const expiredNow = keptId !== null && isExpired(sample.error);
  useEffect(() => {
    if (expiredNow) onExpired();
  }, [expiredNow, onExpired]);
  const sampleErrors = errorsByPath(sample.error instanceof ApiError ? sample.error.problem.fieldErrors : null);
  const errors = new Map([...sampleErrors, ...saveErrors]);
  return (
    <section className="formats-kind" aria-labelledby={`format-${kind}`}>
      <h3 id={`format-${kind}`}>{title}</h3>
      <div className="formats-grid">
        <FormatEditor title={title} format={format} definitions={definitions} errors={errors} onChange={onChange} />
        <Preview title={title} result={shown} error={sample.error} pending={sample.isPending} kept={keptId !== null && shown !== undefined} />
      </div>
      <div className="formats-actions">
        <button type="button" disabled={busy} onClick={onReset}>
          Reset {title} to the default
        </button>
      </div>
    </section>
  );
}

function FormatsForm({ initial, definitions }: { initial: FormatsState; definitions: FieldDefinition[] }) {
  const [draft, setDraft] = useState<FormatSet>(initial.formats);
  const [notice, setNotice] = useState<string | null>(initial.notice);
  const [saved, setSaved] = useState(false);
  const [saveError, setSaveError] = useState<unknown>(null);
  const kept = useKeptPreview(usePreviewId(), initial.formats.list);

  const accept = (state: FormatsState, wasSaved: boolean) => {
    setDraft(state.formats);
    setNotice(state.notice);
    setSaveError(null);
    setSaved(wasSaved);
  };
  const save = useMutation({
    mutationFn: saveFormats,
    onSuccess: (state) => accept(state, true),
    onError: (error) => {
      setSaved(false);
      setSaveError(error);
    },
  });
  const reset = useMutation({
    mutationFn: resetFormat,
    onSuccess: (state) => accept(state, false),
    onError: (error) => setSaveError(error),
  });

  const edit = (kind: 'single' | 'list', next: JiraFormat) => {
    setDraft((current) => ({ ...current, [kind]: next }));
    setSaved(false);
    setSaveError(null);
  };
  const problem = saveError instanceof ApiError ? saveError.problem : null;
  const busy = save.isPending || reset.isPending;
  const show = (kind: 'single' | 'list') => errorsByPath(problem?.fieldErrors, `${kind}.`);

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        save.mutate(draft);
      }}
    >
      {notice ? <p role="status">{notice}</p> : null}
      {kept.expired ? <p role="status">That preview expired — showing the sample.</p> : null}
      {kept.error !== null ? <ErrorNotice error={kept.error} /> : null}
      <FormatSection
        kind="Single"
        title="Single link"
        format={draft.single}
        definitions={definitions}
        saveErrors={show('single')}
        onChange={(next) => edit('single', next)}
        onReset={() => reset.mutate('Single')}
        busy={busy}
        onExpired={kept.markExpired}
        keptId={kept.kind === 'Single' ? kept.id : null}
      />
      <FormatSection
        kind="List"
        title="List and table"
        format={draft.list}
        definitions={definitions}
        saveErrors={show('list')}
        onChange={(next) => edit('list', next)}
        onReset={() => reset.mutate('List')}
        busy={busy}
        onExpired={kept.markExpired}
        keptId={kept.kind === 'List' ? kept.id : null}
      />
      {saveError !== null ? <ErrorNotice error={saveError} /> : null}
      <div className="formats-actions">
        <button type="submit" className="formats-primary" disabled={busy}>
          Save formats
        </button>
        <span role="status">{saved ? 'Formats saved.' : ''}</span>
      </div>
    </form>
  );
}

function FormatsLoader() {
  const formats = useQuery({ queryKey: ['formats'], queryFn: readFormats, staleTime: Infinity, retry: false });
  const fields = useQuery({ queryKey: ['format-fields'], queryFn: readFieldDefinitions, staleTime: Infinity, retry: false });
  if (formats.isError) return <ErrorNotice error={formats.error} />;
  if (fields.isError) return <ErrorNotice error={fields.error} />;
  if (formats.data === undefined || fields.data === undefined) return <Loading label="Loading formats…" />;
  return <FormatsForm initial={formats.data} definitions={fields.data} />;
}

/** The formats page: both formats, every option, reorder by keyboard or pointer, live preview. */
export function FormatsPage() {
  const [client] = useState(() => new QueryClient());
  return (
    <QueryClientProvider client={client}>
      <section aria-labelledby="formats-title">
        <h2 id="formats-title">Formats</h2>
        <FormatsLoader />
      </section>
    </QueryClientProvider>
  );
}
