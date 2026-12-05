import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ServersPage } from '.';

// Same fetch seam as the page-shell tests: the typed client captures fetch at import time.
const net = vi.hoisted(() => {
  const holder: { fetch: (request: Request) => Promise<Response> } = {
    fetch: () => Promise.reject(new Error('no fetch expected')),
  };
  globalThis.fetch = ((request: Request) => holder.fetch(request)) as typeof fetch;
  const NativeRequest = globalThis.Request;
  globalThis.Request = class extends NativeRequest {
    constructor(input: RequestInfo | URL, init?: RequestInit) {
      super(typeof input === 'string' ? new URL(input, 'http://localhost/').href : input, init);
    }
  };
  return holder;
});

const json = (status: number, body: unknown) =>
  new Response(status === 204 ? null : JSON.stringify(body), {
    status,
    headers: { 'Content-Type': status < 300 ? 'application/json' : 'application/problem+json' },
  });

const cloud = {
  id: 'a1',
  name: 'Work cloud',
  kind: 'Cloud',
  baseUrl: 'https://example.atlassian.net',
  email: 'me@example.com',
  allowHttp: false,
  isDefault: true,
};
const onprem = { ...cloud, id: 'b2', name: 'On prem', kind: 'Server', baseUrl: 'https://jira.example.com', email: null, isDefault: false };

type Call = { method: string; path: string; body: unknown };

/** Serves the list from `state` and records every call; `extra` answers the other routes. */
function serve(state: { servers: unknown[]; notice?: string | null }, extra: (c: Call) => Response | undefined = () => undefined) {
  const calls: Call[] = [];
  net.fetch = async (request) => {
    const text = await request.clone().text();
    const call = { method: request.method, path: new URL(request.url).pathname, body: text ? JSON.parse(text) : null };
    calls.push(call);
    if (call.method === 'GET' && call.path === '/api/servers') return json(200, { servers: state.servers, notice: state.notice ?? null });
    return extra(call) ?? json(204, null);
  };
  return calls;
}

describe('servers page: list and form', () => {
  beforeEach(() => vi.restoreAllMocks());

  it('lists servers with the default marked and shows the store notice', async () => {
    serve({ servers: [cloud, onprem], notice: 'Settings were reset.' });
    render(<ServersPage />);
    expect(await screen.findByText('Work cloud')).toBeTruthy();
    expect(screen.getByText('Default')).toBeTruthy();
    expect(screen.getByText('Settings were reset.')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Make Work cloud the default' })).toBeNull();
  });

  it('adds a server and sends the token only in the request, never prefilled', async () => {
    const calls = serve({ servers: [] }, (c) => (c.method === 'POST' ? json(200, cloud) : undefined));
    const user = userEvent.setup();
    render(<ServersPage />);
    await user.click(await screen.findByRole('button', { name: 'Add a server' }));
    expect((screen.getByLabelText('API token') as HTMLInputElement).value).toBe('');
    await user.type(screen.getByLabelText('Name'), 'Work cloud');
    await user.type(screen.getByLabelText('Server URL'), 'https://example.atlassian.net');
    await user.type(screen.getByLabelText('Account email'), 'me@example.com');
    await user.type(screen.getByLabelText('API token'), 'tok-123');
    await user.click(screen.getByRole('button', { name: 'Add server' }));
    await waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.path === '/api/servers')).toBe(true));
    const post = calls.find((c) => c.method === 'POST')!;
    expect(post.body).toMatchObject({ id: null, name: 'Work cloud', kind: 'Cloud', allowHttp: false, token: 'tok-123' });
  });

  it('edits a server with an empty token box and sends token null to keep the saved one', async () => {
    const calls = serve({ servers: [cloud] }, (c) => (c.method === 'PUT' ? json(200, cloud) : undefined));
    const user = userEvent.setup();
    render(<ServersPage />);
    await user.click(await screen.findByRole('button', { name: 'Edit Work cloud' }));
    const token = screen.getByLabelText('API token') as HTMLInputElement;
    expect(token.value).toBe('');
    expect(document.body.textContent).not.toContain('tok-');
    await user.clear(screen.getByLabelText('Name'));
    await user.type(screen.getByLabelText('Name'), 'Renamed');
    await user.click(screen.getByRole('button', { name: 'Save changes' }));
    await waitFor(() => expect(calls.some((c) => c.method === 'PUT')).toBe(true));
    const put = calls.find((c) => c.method === 'PUT')!;
    expect(put.path).toBe('/api/servers/a1');
    expect(put.body).toMatchObject({ id: 'a1', name: 'Renamed', token: null });
  });

});

describe('servers page: http opt-in and remove', () => {
  beforeEach(() => vi.restoreAllMocks());

  it('warns about plain http and blocks saving until the opt-in is ticked', async () => {
    serve({ servers: [] });
    const user = userEvent.setup();
    render(<ServersPage />);
    await user.click(await screen.findByRole('button', { name: 'Add a server' }));
    await user.selectOptions(screen.getByLabelText('Kind'), 'Server');
    expect(screen.queryByText(/not encrypted/)).toBeNull();
    await user.type(screen.getByLabelText('Server URL'), 'http://jira.example.com');
    expect(screen.getByText(/not encrypted/)).toBeTruthy();
    expect((screen.getByRole('button', { name: 'Add server' }) as HTMLButtonElement).disabled).toBe(true);
    await user.click(screen.getByRole('checkbox', { name: /I accept this risk/ }));
    expect((screen.getByRole('button', { name: 'Add server' }) as HTMLButtonElement).disabled).toBe(false);
  });

  it('asks before removing, then deletes and reloads', async () => {
    const state = { servers: [cloud, onprem] };
    const calls = serve(state, (c) => {
      if (c.method === 'DELETE') state.servers = [cloud];
      return undefined;
    });
    const user = userEvent.setup();
    render(<ServersPage />);
    await user.click(await screen.findByRole('button', { name: 'Remove On prem' }));
    expect(calls.some((c) => c.method === 'DELETE')).toBe(false);
    await user.click(screen.getByRole('button', { name: 'Confirm removing On prem' }));
    await waitFor(() => expect(screen.queryByText('On prem')).toBeNull());
    expect(calls.find((c) => c.method === 'DELETE')!.path).toBe('/api/servers/b2');
  });

  it('makes a server the default', async () => {
    const calls = serve({ servers: [cloud, onprem] });
    const user = userEvent.setup();
    render(<ServersPage />);
    await user.click(await screen.findByRole('button', { name: 'Make On prem the default' }));
    await waitFor(() => expect(calls.some((c) => c.path === '/api/servers/b2/default')).toBe(true));
  });

});

describe('servers page: default, test and errors', () => {
  beforeEach(() => vi.restoreAllMocks());

  it('shows the account on a successful test and the typed error on a failed one', async () => {
    serve({ servers: [cloud, onprem] }, (c) =>
      c.path === '/api/servers/a1/test'
        ? json(200, { succeeded: true, account: 'Ada Example', error: null })
        : c.path === '/api/servers/b2/test'
          ? json(200, { succeeded: false, account: null, error: { code: 'TokenRefused', message: 'Jira refused the token.', action: 'Create a new token.' } })
          : undefined,
    );
    const user = userEvent.setup();
    render(<ServersPage />);
    await user.click(await screen.findByRole('button', { name: 'Test Work cloud' }));
    expect((await screen.findByRole('status')).textContent).toBe('Connected as Ada Example.');
    await user.click(screen.getByRole('button', { name: 'Test On prem' }));
    const alert = await screen.findByRole('alert');
    expect(within(alert).getByText('Jira refused the token.')).toBeTruthy();
    expect(within(alert).getByText('Create a new token.')).toBeTruthy();
  });

  it('shows the problem when a save is refused', async () => {
    serve({ servers: [] }, (c) =>
      c.method === 'POST'
        ? json(409, { status: 409, title: 'Conflict', code: 'DuplicateServer', message: 'That server is already configured.', action: 'Edit it instead.' })
        : undefined,
    );
    const user = userEvent.setup();
    render(<ServersPage />);
    await user.click(await screen.findByRole('button', { name: 'Add a server' }));
    await user.type(screen.getByLabelText('Name'), 'x');
    await user.type(screen.getByLabelText('Server URL'), 'https://example.atlassian.net');
    await user.type(screen.getByLabelText('Account email'), 'me@example.com');
    await user.type(screen.getByLabelText('API token'), 't');
    await user.click(screen.getByRole('button', { name: 'Add server' }));
    expect((await screen.findByRole('alert')).textContent).toContain('That server is already configured.');
  });
});
