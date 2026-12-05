import { useState } from 'react';
import { ErrorNotice } from '../components/ErrorNotice';
import { Loading } from '../components/Loading';
import { ServerForm, type JiraServer, type ServerInput } from './ServerForm';
import { ServerItem } from './ServerItem';
import { TestOutcome } from './TestOutcome';
import { useServers } from './useServers';
import './servers.css';

type Editing = { server: JiraServer | null } | null;

/** Servers settings: list, add, edit, remove, default and a connection test. No token is ever read back. */
export function ServersPage() {
  const s = useServers();
  const [editing, setEditing] = useState<Editing>(null);
  const { servers, outcome } = s;

  const open = (server: JiraServer | null) => {
    setEditing({ server });
    s.setOutcome(null);
  };
  const close = () => {
    setEditing(null);
    s.setOutcome(null);
  };
  const save = async (input: ServerInput) => {
    if (await s.save(input)) setEditing(null);
  };

  return (
    <section aria-labelledby="servers-title" className="servers">
      <h2 id="servers-title">Servers</h2>
      {s.notice ? <p className="notice-info">{s.notice}</p> : null}
      {s.error ? <ErrorNotice error={s.error} /> : null}
      {servers === null && !s.error ? <Loading label="Loading servers…" /> : null}
      {servers !== null && servers.length === 0 && editing === null ? (
        <p>No Jira server is configured yet. Add one to copy issues from it.</p>
      ) : null}
      {servers !== null && servers.length > 0 ? (
        <ul className="server-list">
          {servers.map((v) => (
            <ServerItem
              key={v.id}
              server={v}
              busy={s.busy}
              result={outcome?.scope === v.id ? outcome.result : null}
              onTest={() => void s.testSaved(v.id)}
              onEdit={() => open(v)}
              onMakeDefault={() => void s.makeDefault(v.id)}
              onRemove={() => void s.remove(v.id)}
            />
          ))}
        </ul>
      ) : null}
      {editing === null ? (
        <button type="button" className="primary" onClick={() => open(null)}>
          Add a server
        </button>
      ) : (
        <>
          <ServerForm
            key={editing.server?.id ?? 'new'}
            server={editing.server}
            busy={s.busy}
            onSave={(i) => void save(i)}
            onTest={(i) => void s.testInput(i)}
            onCancel={close}
          />
          {outcome?.scope === 'form' ? <TestOutcome result={outcome.result} /> : null}
        </>
      )}
    </section>
  );
}
