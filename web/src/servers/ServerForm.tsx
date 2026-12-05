import { useId, useState, type FormEvent } from 'react';
import type { components } from '../api/schema';

export type ServerInput = components['schemas']['ServerInput'];
export type JiraServer = components['schemas']['JiraServer'];

type Props = {
  /** The server being edited; null adds a new one. */
  server: JiraServer | null;
  busy: boolean;
  onSave: (input: ServerInput) => void;
  onTest: (input: ServerInput) => void;
  onCancel: () => void;
};

export function isPlainHttp(url: string): boolean {
  return /^\s*http:\/\//i.test(url);
}

/** The form's fields and the request they make. */
function useServerFields(server: JiraServer | null) {
  const [name, setName] = useState(server?.name ?? '');
  const [kind, setKind] = useState<ServerInput['kind']>(server?.kind ?? 'Cloud');
  const [baseUrl, setBaseUrl] = useState(server?.baseUrl ?? '');
  const [email, setEmail] = useState(server?.email ?? '');
  const [allowHttp, setAllowHttp] = useState(server?.allowHttp ?? false);
  const [isDefault, setIsDefault] = useState(server?.isDefault ?? false);
  const [token, setToken] = useState('');
  const http = isPlainHttp(baseUrl);
  const input = (): ServerInput => ({
    id: server?.id ?? null,
    name: name.trim(),
    kind,
    baseUrl: baseUrl.trim(),
    email: kind === 'Cloud' ? email.trim() : null,
    allowHttp: http && allowHttp,
    isDefault,
    token: token === '' ? null : token,
  });
  return {
    name, setName, kind, setKind, baseUrl, setBaseUrl, email, setEmail,
    allowHttp, setAllowHttp, isDefault, setIsDefault, token, setToken, http, input,
  };
}

type Fields = ReturnType<typeof useServerFields>;

function HttpWarning({ id, f }: { id: string; f: Fields }) {
  return (
    <div className="field warning" id={id}>
      <p>
        <strong>Plain http is not encrypted.</strong> Your token travels in every request and anyone on the network
        can read it.
      </p>
      <label className="check">
        <input type="checkbox" checked={f.allowHttp} onChange={(e) => f.setAllowHttp(e.target.checked)} /> I accept
        this risk for this server
      </label>
    </div>
  );
}

/** The token box starts empty: the API never returns a token, and blank keeps the saved one. */
function TokenField({ f, editing }: { f: Fields; editing: boolean }) {
  const id = useId();
  const hint = useId();
  return (
    <div className="field">
      <label htmlFor={id}>{f.kind === 'Cloud' ? 'API token' : 'Personal access token'}</label>
      <input
        id={id}
        type="password"
        autoComplete="new-password"
        required={!editing}
        value={f.token}
        aria-describedby={hint}
        onChange={(e) => f.setToken(e.target.value)}
      />
      <p className="hint" id={hint}>
        {editing
          ? 'The saved token is never shown. Leave this blank to keep it, or type a new one to replace it.'
          : 'Stored in your operating system keychain, never in a file.'}
      </p>
    </div>
  );
}

function IdentityFields({ f, warnId }: { f: Fields; warnId: string }) {
  const ids = { name: useId(), kind: useId(), url: useId(), email: useId() };
  return (
    <>
      <div className="field">
        <label htmlFor={ids.name}>Name</label>
        <input id={ids.name} required value={f.name} onChange={(e) => f.setName(e.target.value)} />
      </div>
      <div className="field">
        <label htmlFor={ids.kind}>Kind</label>
        <select id={ids.kind} value={f.kind} onChange={(e) => f.setKind(e.target.value as ServerInput['kind'])}>
          <option value="Cloud">Jira Cloud</option>
          <option value="Server">Jira Server / Data Center</option>
        </select>
      </div>
      <div className="field">
        <label htmlFor={ids.url}>Server URL</label>
        <input
          id={ids.url}
          type="url"
          required
          placeholder="https://example.atlassian.net"
          value={f.baseUrl}
          aria-describedby={f.http ? warnId : undefined}
          onChange={(e) => f.setBaseUrl(e.target.value)}
        />
      </div>
      {f.http ? <HttpWarning id={warnId} f={f} /> : null}
      {f.kind === 'Cloud' ? (
        <div className="field">
          <label htmlFor={ids.email}>Account email</label>
          <input id={ids.email} type="email" required autoComplete="off" value={f.email} onChange={(e) => f.setEmail(e.target.value)} />
        </div>
      ) : null}
    </>
  );
}

/** The add / edit form. */
export function ServerForm({ server, busy, onSave, onTest, onCancel }: Props) {
  const warnId = useId();
  const f = useServerFields(server);
  const blocked = busy || (f.http && !f.allowHttp);

  function submit(event: FormEvent) {
    event.preventDefault();
    onSave(f.input());
    f.setToken('');
  }

  return (
    <form className="server-form" onSubmit={submit} aria-label={server ? `Edit ${server.name}` : 'Add a server'}>
      <IdentityFields f={f} warnId={warnId} />
      <TokenField f={f} editing={server !== null} />
      <label className="check">
        <input type="checkbox" checked={f.isDefault} onChange={(e) => f.setIsDefault(e.target.checked)} /> Use as the
        default server
      </label>
      <div className="actions">
        <button type="submit" className="primary" disabled={blocked}>
          {server ? 'Save changes' : 'Add server'}
        </button>
        <button type="button" disabled={blocked} onClick={() => onTest(f.input())}>
          Test connection
        </button>
        <button type="button" onClick={onCancel}>
          Cancel
        </button>
      </div>
    </form>
  );
}
