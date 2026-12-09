import { ErrorNotice } from '../components/ErrorNotice';
import { countLabel, type CopyState, type PreviewItem } from './types';

type Props = { item: PreviewItem; copy: CopyState; onCopy: () => void };

/** The rendered result in a script-free frame, its cut note, and the one Copy button. */
export function Result({ item, copy, onCopy }: Props) {
  const { result } = item;
  return (
    <div>
      <p className="preview-meta">
        {item.serverName ? `${item.serverName}: ` : ''}
        {countLabel(result.shown)}
      </p>
      {result.cutNote ? <p className="preview-cut">{result.cutNote}</p> : null}
      {/* An empty sandbox: no script, no same-origin access; the page CSP still lets styles and data images through. */}
      <iframe className="preview-frame" title="Preview of the result" sandbox="" srcDoc={result.html} />
      <div className="preview-actions">
        <button type="button" className="primary" onClick={onCopy} disabled={copy.kind === 'copying'}>
          Copy
        </button>
        <span role="status">
          {copy.kind === 'copying' ? 'Copying…' : null}
          {copy.kind === 'done' ? `Copied ${countLabel(copy.shown)} to the clipboard.` : null}
        </span>
        <a href={`/formats?preview=${encodeURIComponent(item.id)}`}>Adjust the format with this result</a>
      </div>
      {copy.kind === 'error' ? <ErrorNotice error={copy.error} /> : null}
    </div>
  );
}
