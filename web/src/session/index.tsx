import { useEffect, useState, type ReactNode } from 'react';
import { ErrorNotice } from '../components/ErrorNotice';
import { Loading } from '../components/Loading';
import { onSignedOut, clearTabSecret } from '../api/client';
import { openSession, type SessionState } from './exchange';

type Props = { children: ReactNode };

function SignedOut({ error }: { error?: unknown }) {
  return (
    <section aria-labelledby="signed-out-title">
      <h2 id="signed-out-title">Not signed in</h2>
      <p>Open this page from the D3SKPASTE tray menu.</p>
      {error !== undefined ? <ErrorNotice error={error} /> : null}
    </section>
  );
}

/** Renders its children only with a live session: exchange from the fragment, or the tab's stored secret. */
export function SessionGate({ children }: Props) {
  const [state, setState] = useState<SessionState | null>(null);

  useEffect(() => {
    let live = true;
    void openSession().then((next) => {
      if (live) setState(next);
    });
    const off = onSignedOut(() => {
      clearTabSecret();
      setState({ kind: 'signedOut' });
    });
    return () => {
      live = false;
      off();
    };
  }, []);

  if (state === null) return <Loading label="Signing in…" />;
  if (state.kind === 'signedOut') return <SignedOut {...(state.error !== undefined ? { error: state.error } : {})} />;
  return <>{children}</>;
}
