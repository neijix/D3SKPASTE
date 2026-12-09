import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, useNavigate } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { PreviewPage } from './index';

// Same fixed-delegate fetch and relative-URL Request as the shell tests: the typed client captures both at import.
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

const ok = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
const problem = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  });

const item = (over: Record<string, unknown> = {}) => ({
  id: 'p1',
  serverName: 'Example',
  result: {
    html: '<table><tr><td>ABC-1</td></tr></table>',
    text: 'ABC-1',
    shown: 2,
    cutNote: null,
    ...over,
  },
});

function mount(url = '/preview') {
  return render(
    <MemoryRouter initialEntries={[url]}>
      <PreviewPage />
    </MemoryRouter>,
  );
}

async function submit(text: string) {
  const user = userEvent.setup();
  await user.type(screen.getByLabelText('Jira link or JQL'), text);
  await user.click(screen.getByRole('button', { name: 'Show preview' }));
  return user;
}

beforeEach(() => {
  net.fetch = () => Promise.reject(new Error('no fetch expected'));
});

describe('preview page: submit and result', () => {
  it('starts empty, with the action disabled and no request', () => {
    mount();
    expect(screen.getByText(/Paste a link or a query/)).toBeTruthy();
    expect(
      (
        screen.getByRole('button', {
          name: 'Show preview',
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true);
  });

  it('shows the result in a script-free sandboxed frame', async () => {
    const fetchMock = vi.fn(async (r: Request) => {
      expect(await r.clone().json()).toEqual({ input: 'project = ABC' });
      return ok(201, item());
    });
    net.fetch = fetchMock;
    mount();
    await submit('project = ABC');
    const frame = (await screen.findByTitle('Preview of the result')) as HTMLIFrameElement;
    expect(frame.getAttribute('sandbox')).toBe('');
    expect(frame.getAttribute('srcdoc')).toContain('ABC-1');
    expect(screen.getByText('Example: 2 issues')).toBeTruthy();
  });

  it('links a ready result to the Formats page with its id, and only then', async () => {
    net.fetch = async () => ok(201, item());
    mount();
    expect(screen.queryByRole('link', { name: 'Adjust the format with this result' })).toBeNull();
    await submit('project = ABC');
    const link = await screen.findByRole('link', { name: 'Adjust the format with this result' });
    expect(link.getAttribute('href')).toBe('/formats?preview=p1');
    expect(link.getAttribute('target')).toBeNull();
  });

  it('shows the cut note', async () => {
    net.fetch = async () => ok(201, item({ cutNote: 'Showing 500 of 900 issues.' }));
    mount();
    await submit('project = ABC');
    expect(await screen.findByText('Showing 500 of 900 issues.')).toBeTruthy();
  });
});

describe('preview page: errors and copy', () => {
  it('shows the error message, its action and the settings link', async () => {
    net.fetch = async () =>
      problem(404, {
        status: 404,
        title: 'UnknownServer',
        code: 'UnknownServer',
        message: 'No server matches this link.',
        action: 'Add the server in settings.',
        settingsLink: '/servers',
      });
    mount();
    await submit('https://other.example.net/browse/ABC-1');
    expect((await screen.findByRole('alert')).textContent).toContain('No server matches this link.');
    expect(screen.getByText('Add the server in settings.')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Open settings' }).getAttribute('href')).toBe('/servers');
    expect(screen.queryByTitle('Preview of the result')).toBeNull();
  });

  it('copies through the API and says how many issues were copied', async () => {
    net.fetch = vi.fn(async (r: Request) =>
      r.url.endsWith('/api/previews/p1/copy') ? ok(200, { shown: 2, cutNote: null }) : ok(201, item()),
    );
    mount();
    const user = await submit('project = ABC');
    await user.click(await screen.findByRole('button', { name: 'Copy' }));
    expect((await screen.findByRole('status')).textContent).toContain('Copied 2 issues to the clipboard.');
  });

  it('shows a copy error with its action and keeps the preview', async () => {
    net.fetch = async (r: Request) =>
      r.url.endsWith('/copy')
        ? problem(503, {
            status: 503,
            title: 'ClipboardUnavailable',
            code: 'ClipboardUnavailable',
            message: 'The clipboard is busy.',
            action: 'Close the app using it and press Copy again.',
          })
        : ok(201, item());
    mount();
    const user = await submit('project = ABC');
    await user.click(await screen.findByRole('button', { name: 'Copy' }));
    expect((await screen.findByRole('alert')).textContent).toContain('The clipboard is busy.');
    expect(screen.getByTitle('Preview of the result')).toBeTruthy();
  });
});

describe('preview page: stored preview by id', () => {
  it('loads a stored preview named by ?id= and shows loading first', async () => {
    let release: () => void = () => {};
    const gate = new Promise<void>((r) => (release = r));
    net.fetch = async (r: Request) => {
      expect(new URL(r.url).pathname).toBe('/api/previews/abc%2F1');
      await gate;
      return ok(200, item());
    };
    mount('/preview?id=abc%2F1');
    expect(screen.getByRole('status').textContent).toContain('Loading');
    release();
    await waitFor(() => expect(screen.getByTitle('Preview of the result')).toBeTruthy());
  });

  it('never lets a pending ?id= load overwrite a newer submit', async () => {
    let release: () => void = () => {};
    const gate = new Promise<void>((r) => (release = r));
    net.fetch = async (r: Request) => {
      if (r.method === 'GET') {
        await gate;
        return ok(200, item({ html: '<p>OLD-RESULT</p>' }));
      }
      return ok(201, item({ html: '<p>NEW-RESULT</p>' }));
    };
    mount('/preview?id=old');
    await submit('project = ABC');
    await waitFor(() =>
      expect(screen.getByTitle('Preview of the result').getAttribute('srcdoc')).toContain('NEW-RESULT'),
    );
    release();
    await new Promise((r) => setTimeout(r, 50));
    expect(screen.getByTitle('Preview of the result').getAttribute('srcdoc')).toContain('NEW-RESULT');
  });
});

describe('preview page: state follows the URL and the shown preview', () => {
  function Leave() {
    const go = useNavigate();
    return <button onClick={() => go('/preview')}>Leave</button>;
  }

  it('goes back to the empty state when ?id= disappears', async () => {
    net.fetch = async () => ok(200, item());
    render(
      <MemoryRouter initialEntries={['/preview?id=p1']}>
        <Leave />
        <PreviewPage />
      </MemoryRouter>,
    );
    await waitFor(() => expect(screen.getByTitle('Preview of the result')).toBeTruthy());
    await userEvent.click(screen.getByRole('button', { name: 'Leave' }));
    expect(await screen.findByText(/Paste a link or a query above/)).toBeTruthy();
    expect(screen.queryByTitle('Preview of the result')).toBeNull();
  });

  it('shows a copy result only for the preview it was made for', async () => {
    let release: () => void = () => {};
    const gate = new Promise<void>((r) => (release = r));
    let created = 0;
    net.fetch = async (r: Request) => {
      if (r.url.endsWith('/copy')) {
        await gate;
        return ok(200, { shown: 2, cutNote: null });
      }
      created++;
      return ok(201, { ...item(), id: `p${created}` });
    };
    mount();
    const user = await submit('project = ABC');
    await user.click(await screen.findByRole('button', { name: 'Copy' }));
    await user.click(screen.getByRole('button', { name: 'Show preview' }));
    await waitFor(() => expect(created).toBe(2));
    release();
    await new Promise((r) => setTimeout(r, 50));
    expect(screen.getByTitle('Preview of the result')).toBeTruthy();
    expect(screen.queryByText(/Copied 2 issues/)).toBeNull();
  });
});
