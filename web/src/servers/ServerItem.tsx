import { useState } from 'react';
import type { JiraServer } from './ServerForm';
import { TestOutcome } from './TestOutcome';
import type { TestResult } from './useServers';

type Props = {
  server: JiraServer;
  busy: boolean;
  result: TestResult | null;
  onTest: () => void;
  onEdit: () => void;
  onMakeDefault: () => void;
  onRemove: () => void;
};

/** One saved server with its actions; removing asks first. */
export function ServerItem({ server: s, busy, result, onTest, onEdit, onMakeDefault, onRemove }: Props) {
  const [confirming, setConfirming] = useState(false);
  return (
    <li className="server-item">
      <div>
        <strong>{s.name}</strong>
        {s.isDefault ? <span className="badge">Default</span> : null}
        <div className="meta">
          {s.kind === 'Cloud' ? 'Jira Cloud' : 'Jira Server'} · {s.baseUrl}
          {s.email ? ` · ${s.email}` : ''}
          {s.allowHttp ? ' · plain http allowed' : ''}
        </div>
      </div>
      <div className="actions">
        <button type="button" disabled={busy} onClick={onTest} aria-label={`Test ${s.name}`}>
          Test
        </button>
        <button type="button" onClick={onEdit} aria-label={`Edit ${s.name}`}>
          Edit
        </button>
        {s.isDefault ? null : (
          <button type="button" disabled={busy} onClick={onMakeDefault} aria-label={`Make ${s.name} the default`}>
            Make default
          </button>
        )}
        {confirming ? (
          <>
            <button type="button" className="danger" disabled={busy} onClick={onRemove} aria-label={`Confirm removing ${s.name}`}>
              Remove and delete its token
            </button>
            <button type="button" onClick={() => setConfirming(false)}>
              Keep
            </button>
          </>
        ) : (
          <button type="button" onClick={() => setConfirming(true)} aria-label={`Remove ${s.name}`}>
            Remove
          </button>
        )}
      </div>
      {result ? <TestOutcome result={result} /> : null}
    </li>
  );
}
