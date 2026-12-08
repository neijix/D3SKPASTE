import { net } from '../test/fakeNet';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { GeneralPage } from './index';

function json(status: number, body: unknown): Response {
  const ok = status < 300;
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': ok ? 'application/json' : 'application/problem+json' },
  });
}

type Update = Record<string, unknown>;
const info = (over: Record<string, unknown> = {}) => ({
  version: '1.2.0',
  identity: 'D3SKPASTE',
  canApplyUpdate: true,
  autostart: 'Off',
  ...over,
});
const extension = {
  folder: 'C:\\Example\\Apps\\D3skPaste\\extension',
  extensionName: 'D3skPaste',
  extensionId: 'abc',
  storeUrl: null,
  browsers: [
    { browser: 'Chrome', extensionsPage: 'chrome://extensions', steps: ['Turn on Developer mode', 'Click Load unpacked'] },
    { browser: 'Edge', extensionsPage: 'edge://extensions', steps: ['Turn on Developer mode', 'Click Load unpacked'] },
    { browser: 'Brave', extensionsPage: 'brave://extensions', steps: ['Turn on Developer mode', 'Click Load unpacked'] },
  ],
};

type Server = { app: Record<string, unknown>; update: Update; calls: string[] };

function serve(server: Server, install: object = extension) {
  net.fetch = vi.fn(async (request: Request) => {
    const path = new URL(request.url).pathname;
    server.calls.push(`${request.method} ${path}`);
    if (path === '/api/app') return json(200, server.app);
    if (path === '/api/app/extension') return json(200, install);
    if (path === '/api/app/update' || path.startsWith('/api/app/update/')) return json(200, server.update);
    if (path === '/api/app/autostart') {
      const body = (await request.json()) as { enabled: boolean };
      server.app = { ...server.app, autostart: body.enabled ? 'On' : 'Off' };
      return json(200, server.app);
    }
    return json(404, {});
  });
}

const fresh = (update: Update): Server => ({ app: info(), update, calls: [] });
const idle = { status: 'Idle', currentVersion: '1.2.0' };

const resetNet = () => {
  net.fetch = () => Promise.reject(new Error('no fetch expected'));
};

describe('general page: start at login', () => {
  beforeEach(resetNet);

  it('turns start at login on and off', async () => {
    const server = fresh(idle);
    serve(server);
    render(<GeneralPage />);
    const box = await screen.findByRole('checkbox', { name: /start d3skpaste when i sign in/i });
    expect((box as HTMLInputElement).checked).toBe(false);
    await userEvent.click(box);
    await waitFor(() => expect((box as HTMLInputElement).checked).toBe(true));
    await userEvent.click(box);
    await waitFor(() => expect((box as HTMLInputElement).checked).toBe(false));
    expect(server.calls.filter((c) => c === 'PUT /api/app/autostart')).toHaveLength(2);
  });

  it('offers to repair a stale start-at-login entry', async () => {
    const server = fresh(idle);
    server.app = info({ autostart: 'Stale' });
    serve(server);
    render(<GeneralPage />);
    await userEvent.click(await screen.findByRole('button', { name: 'Use this copy' }));
    await waitFor(() => expect((screen.getByRole('checkbox') as HTMLInputElement).checked).toBe(true));
  });

  it('shows the error and keeps the box off when the change fails', async () => {
    const server = fresh(idle);
    serve(server);
    const inner = net.fetch;
    net.fetch = vi.fn(async (request: Request) =>
      new URL(request.url).pathname === '/api/app/autostart'
        ? json(500, { status: 500, title: 'Internal', code: 'Internal', message: 'Cannot write the entry.', action: 'Try again.' })
        : inner(request),
    );
    render(<GeneralPage />);
    const box = (await screen.findByRole('checkbox')) as HTMLInputElement;
    await userEvent.click(box);
    expect((await screen.findByRole('alert')).textContent).toContain('Cannot write the entry.');
    expect(box.checked).toBe(false);
  });

});

describe('general page: extension and update checks', () => {
  beforeEach(resetNet);

  it('lists the install steps for Chrome, Edge and Brave with the extension folder', async () => {
    serve(fresh(idle));
    render(<GeneralPage />);
    expect(await screen.findByText('C:\\Example\\Apps\\D3skPaste\\extension')).toBeTruthy();
    for (const name of ['Chrome', 'Edge', 'Brave']) {
      expect(screen.getByRole('heading', { name })).toBeTruthy();
    }
    expect(screen.getByText('chrome://extensions')).toBeTruthy();
    expect(screen.getAllByText('Click Load unpacked')).toHaveLength(3);
  });

  it('links the Chrome Web Store page instead of a folder when the extension comes from the store', async () => {
    const store = 'https://chromewebstore.google.com/detail/abc';
    const steps = ['Restart the browser', 'Open the Chrome Web Store page above'];
    const fromStore = { ...extension, storeUrl: store, browsers: extension.browsers.map((b) => ({ ...b, steps })) };
    serve(fresh(idle), fromStore);
    render(<GeneralPage />);
    const link = await screen.findByRole('link', { name: 'Chrome Web Store page' });
    expect(link.getAttribute('href')).toBe(store);
    expect(screen.queryByText(extension.folder)).toBeNull();
    expect(screen.queryByText('chrome://extensions')).toBeNull();
    expect(screen.getAllByText('Restart the browser')).toHaveLength(3);
  });

  it('says "not in this build" and offers no update button', async () => {
    serve(fresh({ status: 'NotInThisBuild', currentVersion: '1.2.0' }));
    render(<GeneralPage />);
    expect(await screen.findByText('Updates are not part of this build.')).toBeTruthy();
    expect(screen.queryByRole('button', { name: /check for updates/i })).toBeNull();
  });

  it('checks, offers the available version and installs it', async () => {
    const server = fresh(idle);
    serve(server);
    render(<GeneralPage />);
    server.update = { status: 'Available', currentVersion: '1.2.0', availableVersion: '1.3.0' };
    await userEvent.click(await screen.findByRole('button', { name: 'Check for updates' }));
    expect(await screen.findByText('Version 1.3.0 is available.')).toBeTruthy();
    server.update = { status: 'Downloading', currentVersion: '1.2.0', availableVersion: '1.3.0', progress: 0.4 };
    await userEvent.click(screen.getByRole('button', { name: 'Install version 1.3.0' }));
    const bar = await screen.findByRole('progressbar', { name: 'Download progress' });
    expect(bar.getAttribute('value')).toBe('0.4');
    expect(screen.getByText('40%')).toBeTruthy();
    expect(server.calls).toContain('POST /api/app/update/install');
  });

  it('keeps polling after a failed poll and shows the error', async () => {
    const server = fresh({ status: 'Downloading', currentVersion: '1.2.0', progress: 0.1 });
    serve(server);
    const inner = net.fetch;
    let failures = 1;
    net.fetch = vi.fn(async (request: Request) => {
      if (new URL(request.url).pathname === '/api/app/update' && request.method === 'GET' && server.calls.length > 3 && failures-- > 0) {
        return json(500, { status: 500, title: 'Boom', code: 'Boom', message: 'The poll failed.', action: 'Wait.' });
      }
      return inner(request);
    });
    render(<GeneralPage pollMs={10} />);
    expect(await screen.findByText('10%')).toBeTruthy();
    expect((await screen.findByRole('alert')).textContent).toContain('The poll failed.');
    server.update = { status: 'UpToDate', currentVersion: '1.3.0' };
    expect(await screen.findByText('You have the latest version (1.3.0).')).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('follows the progress by polling until the updater settles', async () => {
    const server = fresh({ status: 'Downloading', currentVersion: '1.2.0', progress: 0.1 });
    serve(server);
    render(<GeneralPage pollMs={10} />);
    expect(await screen.findByText('10%')).toBeTruthy();
    server.update = { status: 'Verifying', currentVersion: '1.2.0' };
    expect(await screen.findByText('Verifying the signature…')).toBeTruthy();
    server.update = { status: 'Applying', currentVersion: '1.2.0' };
    expect(await screen.findByText('Installing the update…')).toBeTruthy();
  });

});

describe('general page: update refusal', () => {
  beforeEach(resetNet);

  it('shows the refusal reason', async () => {
    serve(fresh({ status: 'Refused', currentVersion: '1.2.0', reason: 'The signature does not match the pinned key.' }));
    render(<GeneralPage />);
    expect((await screen.findByRole('alert')).textContent).toContain('The signature does not match the pinned key.');
    expect(screen.getByText('The update was refused and not installed.')).toBeTruthy();
  });

  it('shows a typed error when the update check is refused', async () => {
    const server = fresh(idle);
    serve(server);
    const inner = net.fetch;
    net.fetch = vi.fn(async (request: Request) =>
      request.method === 'POST'
        ? json(409, { status: 409, title: 'Conflict', code: 'NotInThisBuild', message: 'Updates are not part of this build.', action: 'Install a released version.' })
        : inner(request),
    );
    render(<GeneralPage />);
    await userEvent.click(await screen.findByRole('button', { name: 'Check for updates' }));
    expect((await screen.findByRole('alert')).textContent).toContain('Updates are not part of this build.');
  });

  it('does not offer to install when this copy cannot apply updates', async () => {
    const server = fresh({ status: 'Available', currentVersion: '1.2.0', availableVersion: '1.3.0' });
    server.app = info({ canApplyUpdate: false });
    serve(server);
    render(<GeneralPage />);
    expect(await screen.findByText(/cannot apply the update itself/)).toBeTruthy();
    expect(screen.queryByRole('button', { name: /install version/i })).toBeNull();
  });
});
