import { useId, useState, type FormEvent } from 'react';
import { useSearchParams } from 'react-router';
import { ErrorNotice } from '../components/ErrorNotice';
import { Loading } from '../components/Loading';
import { Result } from './Result';
import { usePreview } from './usePreview';
import './preview.css';

/** The preview page: paste a URL or JQL, see exactly what Copy would write, copy it. */
export function PreviewPage() {
  const [params] = useSearchParams();
  const { state, copy, show, copyResult } = usePreview(params.get('id'));
  const [input, setInput] = useState('');
  const inputId = useId();
  const hintId = useId();

  function submit(event: FormEvent) {
    event.preventDefault();
    const text = input.trim();
    if (text !== '') show(text);
  }

  return (
    <section aria-labelledby="preview-title">
      <h2 id="preview-title">Preview</h2>
      <form className="preview-form" onSubmit={submit}>
        <label htmlFor={inputId}>Jira link or JQL</label>
        <textarea
          id={inputId}
          aria-describedby={hintId}
          value={input}
          spellCheck={false}
          onChange={(e) => setInput(e.target.value)}
        />
        <p id={hintId} className="preview-hint">
          An issue link, a filter or JQL search link, an issue key, or a JQL query.
        </p>
        <div className="preview-actions">
          <button type="submit" className="primary" disabled={input.trim() === ''}>
            Show preview
          </button>
        </div>
      </form>

      {state.kind === 'empty' ? (
        <p className="preview-hint">Paste a link or a query above to see what Copy would write.</p>
      ) : null}
      {state.kind === 'loading' ? <Loading label="Loading the preview…" /> : null}
      {state.kind === 'error' ? <ErrorNotice error={state.error} /> : null}
      {state.kind === 'ready' ? (
        <Result item={state.item} copy={copy} onCopy={() => void copyResult(state.item.id)} />
      ) : null}
    </section>
  );
}
