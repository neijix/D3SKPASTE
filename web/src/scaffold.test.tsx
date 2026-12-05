import { net } from './test/fakeNet';
import { render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import { readTabSecret, storeTabSecret } from './api/client';
import { resetSessionAttempt } from './session/exchange';

function json(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': status === 200 ? 'application/json' : 'application/problem+json' },
  });
}

const problem401 = {
  status: 401,
  title: 'Unauthorized',
  code: 'Unauthorized',
  message: 'Your session ended.',
  action: 'Open the page again from the tray.',
};

describe('page shell', () => {
  beforeEach(() => {
    window.sessionStorage.clear();
    window.history.replaceState(null, '', '/preview');
    resetSessionAttempt();
  });
  afterEach(() => vi.unstubAllGlobals());

  it('renders the app heading', () => {
    render(<App />);
    expect(screen.getByRole('heading', { name: 'D3skPaste' })).toBeTruthy();
  });

  it('shows the signed-out page when the tab has no secret', async () => {
    const fetchMock = vi.fn();
    net.fetch = fetchMock;
    render(<App />);
    expect(await screen.findByText(/Open this page from the D3SKPASTE tray menu/)).toBeTruthy();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('exchanges the fragment token, removes it from the address and keeps the secret in the tab', async () => {
    window.history.replaceState(null, '', '/preview#token=one-time');
    const fetchMock = vi.fn(async (input: Request) => {
      expect(await input.clone().json()).toEqual({ token: 'one-time' });
      return json(200, { tabSecret: 's3cret', expiresAt: '2030-01-01T00:00:00Z' });
    });
    net.fetch = fetchMock;
    render(<App />);
    expect(await screen.findByRole('navigation', { name: 'Pages' })).toBeTruthy();
    expect(window.location.hash).toBe('');
    expect(window.location.href).not.toContain('one-time');
    expect(readTabSecret()).toBe('s3cret');
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('after a reload, verifies the stored secret and sends it in the header', async () => {
    storeTabSecret('kept');
    const fetchMock = vi.fn(async (input: Request) => {
      expect(input.headers.get('X-D3skPaste-Tab')).toBe('kept');
      return json(200, { expiresAt: '2030-01-01T00:00:00Z' });
    });
    net.fetch = fetchMock;
    render(<App />);
    expect(await screen.findByRole('navigation', { name: 'Pages' })).toBeTruthy();
  });

  it('shows the signed-out page and drops the secret when the server answers 401', async () => {
    storeTabSecret('stale');
    net.fetch = vi.fn(async () => json(401, problem401));
    render(<App />);
    expect(await screen.findByText(/Open this page from the D3SKPASTE tray menu/)).toBeTruthy();
    await waitFor(() => expect(readTabSecret()).toBeNull());
  });

  it('shows the error message and its action when the exchange is refused', async () => {
    window.history.replaceState(null, '', '/preview#token=bad');
    net.fetch = vi.fn(async () => json(401, problem401));
    render(<App />);
    expect((await screen.findByRole('alert')).textContent).toContain('Your session ended.');
    expect(screen.getByText('Open the page again from the tray.')).toBeTruthy();
    expect(window.location.hash).toBe('');
  });
});
