import { useCallback, useEffect, useState } from 'react';
import { api, unwrap } from '../api/client';
import type { components } from '../api/schema';
import { ErrorNotice } from '../components/ErrorNotice';
import { Loading } from '../components/Loading';
import './general.css';

type AppInfo = components['schemas']['AppInfo'];
type ExtensionInstall = components['schemas']['ExtensionInstall'];
type UpdateState = components['schemas']['UpdateState'];

type Load<T> = { status: 'loading' } | { status: 'error'; error: unknown } | { status: 'ok'; data: T };

const LOADING = { status: 'loading' } as const;

/** Loads once on mount; the setter replaces the loaded value after a change. */
function useLoaded<T>(read: () => Promise<T>): [Load<T>, (data: T) => void] {
  const [state, setState] = useState<Load<T>>(LOADING);
  useEffect(() => {
    let live = true;
    read().then(
      (data) => live && setState({ status: 'ok', data }),
      (error: unknown) => live && setState({ status: 'error', error }),
    );
    return () => {
      live = false;
    };
    // The reader is a module-level call; the page loads once.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  const set = useCallback((data: T) => setState({ status: 'ok', data }), []);
  return [state, set];
}

function AutostartSection({ info, onInfo }: { info: AppInfo; onInfo: (info: AppInfo) => void }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  const { autostart, version } = info;

  const change = async (enabled: boolean) => {
    setBusy(true);
    setError(null);
    try {
      onInfo(unwrap(await api.PUT('/api/app/autostart', { body: { enabled } })));
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      <p className="general-muted">Version {version}</p>
      <label className="general-check">
        <input
          type="checkbox"
          checked={autostart === 'On'}
          disabled={busy}
          aria-describedby={autostart === 'Stale' ? 'autostart-stale' : undefined}
          onChange={(e) => void change(e.target.checked)}
        />
        Start D3skPaste when I sign in
      </label>
      {autostart === 'Stale' ? (
        <p id="autostart-stale" className="general-muted">
          Start at login points to another copy of the app.{' '}
          <button type="button" disabled={busy} onClick={() => void change(true)}>
            Use this copy
          </button>
        </p>
      ) : null}
      {error !== null ? <ErrorNotice error={error} /> : null}
    </>
  );
}

/** Where the extension comes from: its store page, or the folder to load unpacked. */
function ExtensionSource({ install }: { install: ExtensionInstall }) {
  const store = install.storeUrl ?? null;
  if (store !== null) {
    return (
      <p>
        The extension <strong>{install.extensionName}</strong> comes from its{' '}
        <a href={store} target="_blank" rel="noreferrer">
          Chrome Web Store page
        </a>
        . On Windows, the setup has already offered it to each browser.
      </p>
    );
  }
  return (
    <>
      <p>
        Load the unpacked extension <strong>{install.extensionName}</strong> from this folder:
      </p>
      <p>
        <code className="general-path">{install.folder}</code>
      </p>
    </>
  );
}

function BrowserSteps({ install }: { install: ExtensionInstall }) {
  const store = install.storeUrl ?? null;
  return (
    <>
      <ExtensionSource install={install} />
      {install.browsers.map((browser) => (
        <section key={browser.browser} aria-labelledby={`browser-${browser.browser}`}>
          <h4 id={`browser-${browser.browser}`}>{browser.browser}</h4>
          {store === null ? (
            <p>
              Open <code>{browser.extensionsPage}</code> in the address bar, then:
            </p>
          ) : null}
          <ol>
            {browser.steps.map((step) => (
              <li key={step}>{step}</li>
            ))}
          </ol>
        </section>
      ))}
    </>
  );
}

function ExtensionSection() {
  const [state] = useLoaded<ExtensionInstall>(async () => unwrap(await api.GET('/api/app/extension')));
  if (state.status === 'loading') return <Loading />;
  if (state.status === 'error') return <ErrorNotice error={state.error} />;
  return <BrowserSteps install={state.data} />;
}

const ACTIVE = new Set<UpdateState['status']>(['Checking', 'Downloading', 'Verifying', 'Applying']);

/** The plain-words line for each update state. */
function describe(update: UpdateState): string {
  switch (update.status) {
    case 'NotInThisBuild':
      return 'Updates are not part of this build.';
    case 'Idle':
      return 'Not checked yet.';
    case 'Checking':
      return 'Checking for updates…';
    case 'UpToDate':
      return `You have the latest version (${update.currentVersion}).`;
    case 'Available':
      return `Version ${update.availableVersion ?? ''} is available.`;
    case 'Downloading':
      return 'Downloading the update…';
    case 'Verifying':
      return 'Verifying the signature…';
    case 'Applying':
      return 'Installing the update…';
    case 'Refused':
      return 'The update was refused and not installed.';
    case 'Failed':
      return 'The update failed.';
  }
}

/** While the updater works, ask again until it settles; a failed poll reports its error and tries again. */
function useUpdatePoll(
  state: Load<UpdateState>,
  set: (data: UpdateState) => void,
  setError: (error: unknown) => void,
  pollMs: number,
) {
  const [attempt, setAttempt] = useState(0);
  const status = state.status === 'ok' ? state.data.status : null;
  useEffect(() => {
    if (status === null || !ACTIVE.has(status)) return;
    const timer = window.setTimeout(() => {
      api
        .GET('/api/app/update')
        .then((result) => {
          const next = unwrap(result);
          setError(null);
          set(next);
        })
        .catch((e: unknown) => {
          setError(e);
          setAttempt((n) => n + 1);
        });
    }, pollMs);
    return () => window.clearTimeout(timer);
  }, [status, state, pollMs, set, setError, attempt]);
}

function UpdateSection({ pollMs, canApply }: { pollMs: number; canApply: boolean }) {
  const [state, set] = useLoaded<UpdateState>(async () => unwrap(await api.GET('/api/app/update')));
  const [error, setError] = useState<unknown>(null);
  useUpdatePoll(state, set, setError, pollMs);

  const run = useCallback(
    async (path: '/api/app/update/check' | '/api/app/update/install') => {
      setError(null);
      try {
        set(unwrap(await api.POST(path)));
      } catch (e) {
        setError(e);
      }
    },
    [set],
  );

  if (state.status === 'loading') return <Loading />;
  if (state.status === 'error') return <ErrorNotice error={state.error} />;
  const update = state.data;
  const busy = ACTIVE.has(update.status);
  const refused = update.status === 'Refused' || update.status === 'Failed';

  return (
    <>
      <p role="status">{describe(update)}</p>
      {update.status === 'Downloading' && typeof update.progress === 'number' ? (
        <p>
          <progress
            max={1}
            value={Math.min(Math.max(update.progress, 0), 1)}
            aria-label="Download progress"
          />{' '}
          {Math.round(Math.min(Math.max(update.progress, 0), 1) * 100)}%
        </p>
      ) : null}
      {refused && update.reason ? (
        <div className="notice" role="alert">
          <p>
            <strong>Reason:</strong> {update.reason}
          </p>
        </div>
      ) : null}
      {update.status !== 'NotInThisBuild' ? (
        <p className="general-actions">
          <button type="button" disabled={busy} onClick={() => void run('/api/app/update/check')}>
            Check for updates
          </button>
          {update.status === 'Available' && canApply ? (
            <button type="button" onClick={() => void run('/api/app/update/install')}>
              Install version {update.availableVersion ?? ''}
            </button>
          ) : null}
        </p>
      ) : null}
      {update.status === 'Available' && !canApply ? (
        <p className="general-muted">This copy cannot apply the update itself; install the new version by hand.</p>
      ) : null}
      {error !== null ? <ErrorNotice error={error} /> : null}
    </>
  );
}

export function GeneralPage({ pollMs = 1000 }: { pollMs?: number }) {
  const [info, setInfo] = useLoaded<AppInfo>(async () => unwrap(await api.GET('/api/app')));
  const wait = info.status === 'loading' ? <Loading /> : info.status === 'error' ? <ErrorNotice error={info.error} /> : null;
  return (
    <section aria-labelledby="general-title">
      <h2 id="general-title">General</h2>
      <section aria-labelledby="general-login">
        <h3 id="general-login">Start at login</h3>
        {wait}
        {info.status === 'ok' ? <AutostartSection info={info.data} onInfo={setInfo} /> : null}
      </section>
      <section aria-labelledby="general-extension">
        <h3 id="general-extension">Browser extension</h3>
        <ExtensionSection />
      </section>
      <section aria-labelledby="general-updates">
        <h3 id="general-updates">Updates</h3>
        {wait}
        {info.status === 'ok' ? <UpdateSection pollMs={pollMs} canApply={info.data.canApplyUpdate} /> : null}
      </section>
    </section>
  );
}
