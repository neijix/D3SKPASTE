import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, NavLink } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { FormatsPage } from './index';

// Hoisted: the typed client captures the global fetch and Request when it is created, at import time.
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

type Format = { kind: 'Single' | 'List'; fields: { field: string }[] };
const format = (kind: 'Single' | 'List') => ({
  kind,
  fields: [{ field: 'key', bold: false, italic: false, textBefore: '', textAfter: '', columnName: '' }],
  footer: true,
  icons: true,
  statusColors: true,
});
const rendered = (html: string) => ({ html, text: html, shown: 1, cutNote: null });
const problem = (status: number, code: string) => ({ status, title: code, code, message: `${code} happened.`, action: 'Retry.' });

type Call = { path: string; body: unknown };

function serve(keptKind: 'Single' | 'List', keptAnswer?: () => Response): Call[] {
  const calls: Call[] = [];
  const json = (status: number, body: unknown) =>
    new Response(JSON.stringify(body), {
      status,
      headers: { 'Content-Type': status < 400 ? 'application/json' : 'application/problem+json' },
    });
  net.fetch = async (request: Request) => {
    const path = new URL(request.url).pathname;
    const text = await request.text();
    const body: unknown = text === '' ? null : JSON.parse(text);
    calls.push({ path, body });
    if (path === '/api/formats') return json(200, { formats: { single: format('Single'), list: format('List') }, notice: null });
    if (path === '/api/formats/fields') return json(200, [{ id: 'key', label: 'Key' }]);
    if (path === '/api/formats/sample') return json(200, rendered('SAMPLE'));
    if (path === '/api/previews/p1/render') return keptAnswer ? keptAnswer() : json(200, { kind: keptKind, result: rendered('KEPT') });
    return json(500, problem(500, 'Internal'));
  };
  return calls;
}

const section = (name: string) => screen.getByRole('region', { name });
const frameOf = (name: string) => within(section(name)).getByTitle(`${name} preview (HTML)`) as HTMLIFrameElement;

function open(entry = '/formats?preview=p1') {
  render(
    <MemoryRouter initialEntries={[entry]}>
      <NavLink to="/formats">plain formats</NavLink>
      <FormatsPage />
    </MemoryRouter>,
  );
}

const respond = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': status < 400 ? 'application/json' : 'application/problem+json' },
  });
const notFound = () => respond(404, problem(404, 'PreviewNotFound'));

beforeEach(() => {
  net.fetch = () => Promise.reject(new Error('no fetch expected'));
});

describe('FormatsPage with a kept preview', () => {
  it('shows the kept preview in the section of its kind and the sample in the other', async () => {
    const calls = serve('List');
    open();
    await waitFor(() => expect(frameOf('List and table').srcdoc).toBe('KEPT'));
    expect(within(section('List and table')).getByText('Your preview')).toBeTruthy();
    expect(frameOf('Single link').srcdoc).toBe('SAMPLE');
    expect(within(section('Single link')).queryByText('Your preview')).toBeNull();
    const probe = calls.find((c) => c.path === '/api/previews/p1/render')!;
    expect((probe.body as { format: Format }).format.kind).toBe('List');
    expect(screen.queryByText(/expired/)).toBeNull();
  });

  it('uses the Single section for a single-issue preview', async () => {
    serve('Single');
    open();
    await waitFor(() => expect(frameOf('Single link').srcdoc).toBe('KEPT'));
    expect(frameOf('List and table').srcdoc).toBe('SAMPLE');
  });

  it('falls back to the sample in both sections with one note for an expired id', async () => {
    const calls = serve('List', () =>
      new Response(JSON.stringify(problem(404, 'PreviewNotFound')), { status: 404, headers: { 'Content-Type': 'application/problem+json' } }),
    );
    open();
    await screen.findAllByText('That preview expired — showing the sample.');
    await waitFor(() => expect(frameOf('Single link').srcdoc).toBe('SAMPLE'));
    expect(frameOf('List and table').srcdoc).toBe('SAMPLE');
    expect(screen.getAllByText('That preview expired — showing the sample.')).toHaveLength(1);
    expect(screen.queryByRole('alert')).toBeNull();
    expect(calls.filter((c) => c.path === '/api/previews/p1/render')).toHaveLength(1);
  });

  it('shows the sample and the error notice when learning the kind fails otherwise', async () => {
    serve('List', () =>
      new Response(JSON.stringify(problem(500, 'Internal')), { status: 500, headers: { 'Content-Type': 'application/problem+json' } }),
    );
    open();
    await screen.findByText(/Internal happened/);
    await waitFor(() => expect(frameOf('List and table').srcdoc).toBe('SAMPLE'));
    expect(frameOf('Single link').srcdoc).toBe('SAMPLE');
    expect(screen.queryByText(/expired/)).toBeNull();
  });

  it('is unchanged without ?preview=', async () => {
    const calls = serve('List');
    open('/formats');
    await waitFor(() => expect(frameOf('List and table').srcdoc).toBe('SAMPLE'));
    expect(calls.some((c) => c.path.startsWith('/api/previews'))).toBe(false);
    expect(screen.queryByText('Your preview')).toBeNull();
  });

});

describe('FormatsPage following its kept preview over time', () => {
  it('marks the preview expired when a later render answers 404', async () => {
    let n = 0;
    const calls = serve('List', () => (++n <= 2 ? respond(200, { kind: 'List', result: rendered('KEPT') }) : notFound()));
    open();
    await waitFor(() => expect(frameOf('List and table').srcdoc).toBe('KEPT'));
    await userEvent.setup().click(within(section('List and table')).getByRole('checkbox', { name: /footer/i }));
    await screen.findAllByText('That preview expired — showing the sample.');
    await waitFor(() => expect(frameOf('List and table').srcdoc).toBe('SAMPLE'));
    expect(screen.getAllByText('That preview expired — showing the sample.')).toHaveLength(1);
    expect(screen.queryByRole('alert')).toBeNull();
    expect(within(section('List and table')).queryByText('Your preview')).toBeNull();
    const before = calls.filter((c) => c.path === '/api/previews/p1/render').length;
    await new Promise((r) => setTimeout(r, 400));
    expect(calls.filter((c) => c.path === '/api/previews/p1/render')).toHaveLength(before);
  });

  it('goes back to the sample when the route drops ?preview=', async () => {
    serve('List');
    open();
    await waitFor(() => expect(frameOf('List and table').srcdoc).toBe('KEPT'));
    await userEvent.setup().click(screen.getByRole('link', { name: 'plain formats' }));
    await waitFor(() => expect(frameOf('List and table').srcdoc).toBe('SAMPLE'));
    expect(screen.queryByText('Your preview')).toBeNull();
  });

  it('shows Your preview only over a kept render, never over the sample HTML', async () => {
    let probed = false;
    let release: () => void = () => {};
    const gate = new Promise<void>((r) => (release = r));
    net.fetch = async (request: Request) => {
      const path = new URL(request.url).pathname;
      if (path === '/api/formats') return respond(200, { formats: { single: format('Single'), list: format('List') }, notice: null });
      if (path === '/api/formats/fields') return respond(200, [{ id: 'key', label: 'Key' }]);
      if (path === '/api/formats/sample') return respond(200, rendered('SAMPLE'));
      if (path === '/api/previews/p1/render') {
        // The first call learns the kind at once; the section's own render waits.
        if (probed) await gate;
        probed = true;
        return respond(200, { kind: 'List', result: rendered('KEPT') });
      }
      return respond(500, problem(500, 'Internal'));
    };
    open();
    await waitFor(() => expect(probed).toBe(true));
    await waitFor(() => expect(frameOf('Single link').srcdoc).toBe('SAMPLE'));
    // While the kept render is pending, the section shows neither the label nor the sample's HTML.
    expect(within(section('List and table')).queryByTitle('List and table preview (HTML)')).toBeNull();
    expect(within(section('List and table')).queryByText('Your preview')).toBeNull();
    release();
    await waitFor(() => expect(frameOf('List and table').srcdoc).toBe('KEPT'));
    expect(within(section('List and table')).getByText('Your preview')).toBeTruthy();
  });

  it('shows the field errors of a 400 from the kept render as for the sample', async () => {
    let n = 0;
    serve('List', () =>
      ++n <= 2
        ? respond(200, { kind: 'List', result: rendered('KEPT') })
        : respond(400, { ...problem(400, 'InvalidSettings'), fieldErrors: [{ path: 'fields[0].color', message: 'Use a color such as #0052CC.' }] }),
    );
    open();
    await waitFor(() => expect(frameOf('List and table').srcdoc).toBe('KEPT'));
    await userEvent.setup().click(within(section('List and table')).getByRole('checkbox', { name: /footer/i }));
    await screen.findByText('Use a color such as #0052CC.');
    expect(screen.getByText('Fix the marked options to update the preview.')).toBeTruthy();
    expect(screen.queryByText(/expired/)).toBeNull();
  });
});
