import { ApiError } from '../api/client';
import { ErrorNotice } from '../components/ErrorNotice';
import { Loading } from '../components/Loading';
import type { RenderedResult } from './api';

type Props = { title: string; result: RenderedResult | undefined; error: unknown; pending: boolean; kept?: boolean };

/** The sample, or the user's kept preview when `kept` is set, as the app renders it for Copy. The HTML runs in an empty sandbox: no script, no navigation. */
export function Preview({ title, result, error, pending, kept = false }: Props) {
  const fieldErrorsShown = error instanceof ApiError && (error.problem.fieldErrors?.length ?? 0) > 0;
  return (
    <section aria-label={`${title} preview`}>
      <h4>{title} preview</h4>
      {kept ? <p>Your preview</p> : null}
      {error !== undefined && error !== null && !fieldErrorsShown ? <ErrorNotice error={error} /> : null}
      {fieldErrorsShown ? <p className="formats-error">Fix the marked options to update the preview.</p> : null}
      {pending && result === undefined ? <Loading label="Rendering the preview…" /> : null}
      {result ? (
        <>
          <iframe
            className="formats-preview-frame"
            title={`${title} preview (HTML)`}
            sandbox=""
            srcDoc={result.html}
          />
          <pre className="formats-preview-text" aria-label={`${title} preview (plain text)`}>
            {result.text}
          </pre>
          {result.cutNote ? <p>{result.cutNote}</p> : null}
        </>
      ) : null}
    </section>
  );
}
