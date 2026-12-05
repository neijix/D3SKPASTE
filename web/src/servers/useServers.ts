import { useCallback, useEffect, useState } from 'react';
import { api, unwrap, unwrapEmpty } from '../api/client';
import type { components } from '../api/schema';
import type { JiraServer, ServerInput } from './ServerForm';

export type TestResult = components['schemas']['ServerTestResult'];

/** Where a test result belongs: one saved server (its id), or the open form ('form'). */
export type Outcome = { scope: string; result: TestResult } | null;

/** The servers list and every call the page makes; no token is ever read back. */
export function useServers() {
  const [servers, setServers] = useState<JiraServer[] | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [outcome, setOutcome] = useState<Outcome>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    try {
      const state = unwrap(await api.GET('/api/servers'));
      setServers(state.servers);
      setNotice(state.notice);
    } catch (e) {
      setError(e);
    }
  }, []);

  useEffect(() => {
    // The first load fills state once the answer arrives.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load();
  }, [load]);

  /** Runs one call; true when it succeeded. */
  async function run(action: () => Promise<void>): Promise<boolean> {
    setBusy(true);
    setError(null);
    try {
      await action();
      return true;
    } catch (e) {
      setError(e);
      return false;
    } finally {
      setBusy(false);
    }
  }

  const save = (input: ServerInput) =>
    run(async () => {
      if (input.id === null) unwrap(await api.POST('/api/servers', { body: input }));
      else unwrap(await api.PUT('/api/servers/{id}', { params: { path: { id: input.id } }, body: input }));
      setOutcome(null);
      await load();
    });

  const testInput = (input: ServerInput) =>
    run(async () => {
      setOutcome({ scope: 'form', result: unwrap(await api.POST('/api/servers/test', { body: input })) });
    });

  const testSaved = (id: string) =>
    run(async () => {
      const result = unwrap(await api.POST('/api/servers/{id}/test', { params: { path: { id } } }));
      setOutcome({ scope: id, result });
    });

  const makeDefault = (id: string) =>
    run(async () => {
      unwrapEmpty(await api.POST('/api/servers/{id}/default', { params: { path: { id } } }));
      await load();
    });

  const remove = (id: string) =>
    run(async () => {
      unwrapEmpty(await api.DELETE('/api/servers/{id}', { params: { path: { id } } }));
      setOutcome(null);
      await load();
    });

  return { servers, notice, error, outcome, busy, setOutcome, save, testInput, testSaved, makeDefault, remove };
}
