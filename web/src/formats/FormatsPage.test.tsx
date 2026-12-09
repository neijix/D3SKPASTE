import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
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

type Field = {
  field: string;
  bold: boolean;
  italic: boolean;
  color?: string | null;
  textBefore: string;
  textAfter: string;
  columnName: string;
};
type Format = {
  kind: 'Single' | 'List';
  fields: Field[];
  headerColor?: string | null;
  footerColor?: string | null;
  rowColor?: string | null;
  alternateRowColor?: string | null;
  footer: boolean;
  icons: boolean;
  statusColors: boolean;
};

const field = (id: string): Field => ({ field: id, bold: false, italic: false, textBefore: '', textAfter: '', columnName: '' });
const format = (kind: 'Single' | 'List', ids: string[]): Format => ({
  kind,
  fields: ids.map(field),
  footer: true,
  icons: true,
  statusColors: true,
});
const state = () => ({
  formats: { single: format('Single', ['key', 'summary']), list: format('List', ['key', 'summary', 'status']) },
  notice: null,
});
const definitions = ['key', 'summary', 'status', 'assignee'].map((id) => ({ id, label: id[0]!.toUpperCase() + id.slice(1) }));

function json(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': status < 400 ? 'application/json' : 'application/problem+json' },
  });
}

type Call = { method: string; path: string; body: unknown };

function serve(handlers: Partial<Record<string, (body: unknown) => Response>> = {}): Call[] {
  const calls: Call[] = [];
  net.fetch = async (request: Request) => {
    const path = new URL(request.url).pathname;
    const method = request.method;
    const text = await request.text();
    const body: unknown = text === '' ? null : JSON.parse(text);
    calls.push({ method, path, body });
    const custom = handlers[`${method} ${path}`];
    if (custom) return custom(body);
    if (method === 'GET' && path === '/api/formats') return json(200, state());
    if (method === 'GET' && path === '/api/formats/fields') return json(200, definitions);
    if (method === 'POST' && path === '/api/formats/sample') {
      const sent = body as { format: Format };
      return json(200, {
        html: `<p>${sent.format.fields.map((f) => f.field).join('|')}</p>`,
        text: sent.format.fields.map((f) => f.field).join('|'),
        shown: 1,
        cutNote: null,
      });
    }
    return json(500, { status: 500, title: 'x', code: 'Internal', message: 'Unexpected call.', action: 'None.' });
  };
  return calls;
}

const samples = (calls: Call[], kind: string) =>
  calls.filter((c) => c.path === '/api/formats/sample' && (c.body as { format: Format }).format.kind === kind);
const lastFormat = (calls: Call[], kind: string) => (samples(calls, kind).at(-1)!.body as { format: Format }).format;

async function open() {
  render(
    <MemoryRouter initialEntries={['/formats']}>
      <FormatsPage />
    </MemoryRouter>,
  );
  await screen.findByRole('heading', { name: 'Single link' });
}

function rowsOf(kind: string): string[] {
  const section = screen.getByRole('region', { name: kind });
  const list = within(section).getByRole('list', { name: `${kind} fields` });
  return within(list)
    .getAllByRole('listitem')
    .map((li) => li.getAttribute('data-field') ?? '');
}

beforeEach(() => {
  net.fetch = () => Promise.reject(new Error('no fetch expected'));
});

describe('FormatsPage options and preview', () => {
  it('shows both formats with every option of the format record', async () => {
    serve();
    await open();
    expect(screen.getByRole('heading', { name: 'List and table' })).toBeTruthy();
    expect(rowsOf('Single link')).toEqual(['key', 'summary']);
    expect(rowsOf('List and table')).toEqual(['key', 'summary', 'status']);
    const list = screen.getByRole('region', { name: 'List and table' });
    for (const name of [
      'Bold Key',
      'Italic Key',
      'Color of Key',
      'Text before Key',
      'Text after Key',
      'Column name of Key',
      'Header color of List and table',
      'Footer color of List and table',
      'Row color of List and table',
      'Alternate row color of List and table',
      'Show the footer in List and table',
      'Show issue-type icons in List and table',
      'Color the status in List and table',
    ]) {
      expect(within(list).getByLabelText(name)).toBeTruthy();
    }
  });

});

describe('FormatsPage single-link options and live preview', () => {
  it('offers the single-link editor only the options that change a single link', async () => {
    serve();
    await open();
    const single = screen.getByRole('region', { name: 'Single link' });
    for (const name of ['Bold Key', 'Italic Key', 'Color of Key', 'Text before Key', 'Text after Key']) {
      expect(within(single).getByLabelText(name)).toBeTruthy();
    }
    expect(within(single).getByLabelText('Show issue-type icons in Single link')).toBeTruthy();
    expect(within(single).getByLabelText('Color the status in Single link')).toBeTruthy();
    for (const name of [
      'Column name of Key',
      'Header color of Single link',
      'Footer color of Single link',
      'Row color of Single link',
      'Alternate row color of Single link',
      'Show the footer in Single link',
    ]) {
      expect(within(single).queryByLabelText(name)).toBeNull();
    }
    expect(await within(single).findByTitle('Single link preview (HTML)')).toBeTruthy();
  });

  it('renders the live preview from the API sample, HTML in an empty sandbox', async () => {
    serve();
    await open();
    const frame = await screen.findByTitle('List and table preview (HTML)');
    expect(frame.getAttribute('sandbox')).toBe('');
    expect(frame.getAttribute('srcdoc')).toBe('<p>key|summary|status</p>');
    expect(screen.getByLabelText('List and table preview (plain text)').textContent).toBe('key|summary|status');
  });

  it('sends every changed option to the sample call', async () => {
    const calls = serve();
    await open();
    const user = userEvent.setup();
    const section = screen.getByRole('region', { name: 'List and table' });
    await user.click(within(section).getByLabelText('Bold Key'));
    await user.click(within(section).getByLabelText('Italic Key'));
    await user.type(within(section).getByLabelText('Color of Key'), '#112233');
    await user.type(within(section).getByLabelText('Text before Key'), 'before');
    await user.type(within(section).getByLabelText('Text after Key'), 'after');
    await user.type(within(section).getByLabelText('Column name of Key'), 'Ticket');
    await user.type(within(section).getByLabelText('Header color of List and table'), '#AA0000');
    await user.click(within(section).getByLabelText('Show the footer in List and table'));
    await user.click(within(section).getByLabelText('Show issue-type icons in List and table'));
    await user.click(within(section).getByLabelText('Color the status in List and table'));
    await waitFor(() => expect(lastFormat(calls, 'List').fields[0]?.columnName).toBe('Ticket'));
    const sent = lastFormat(calls, 'List');
    expect(sent.fields[0]).toMatchObject({
      bold: true,
      italic: true,
      color: '#112233',
      textBefore: 'before',
      textAfter: 'after',
      columnName: 'Ticket',
    });
    expect(sent).toMatchObject({ headerColor: '#AA0000', footer: false, icons: false, statusColors: false });
  });
});

describe('FormatsPage reordering and fields', () => {
  it('reorders by keyboard with the move buttons and keeps focus on the moved row', async () => {
    const calls = serve();
    await open();
    const user = userEvent.setup();
    const section = screen.getByRole('region', { name: 'List and table' });
    const down = within(section).getByRole('button', { name: 'Move Key down' });
    down.focus();
    await user.keyboard('{Enter}');
    expect(rowsOf('List and table')).toEqual(['summary', 'key', 'status']);
    expect(within(section).getByRole('button', { name: 'Move Key down' })).toBe(document.activeElement);
    expect(within(section).getByText('Key moved to position 2 of 3.')).toBeTruthy();
    await waitFor(() => expect(lastFormat(calls, 'List').fields.map((f) => f.field)).toEqual(['summary', 'key', 'status']));
    expect((within(section).getByRole('button', { name: 'Move Summary up' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('reorders by pointer drag and drop', async () => {
    serve();
    await open();
    const section = screen.getByRole('region', { name: 'List and table' });
    const list = within(section).getByRole('list', { name: 'List and table fields' });
    const rows = within(list).getAllByRole('listitem');
    const grip = within(rows[0]!).getByTestId('grip-0');
    fireEvent.dragStart(grip);
    fireEvent.dragOver(rows[2]!);
    fireEvent.drop(rows[2]!);
    fireEvent.dragEnd(grip);
    expect(rowsOf('List and table')).toEqual(['summary', 'status', 'key']);
  });

  it('adds an unused field and removes a chosen one', async () => {
    serve();
    await open();
    const user = userEvent.setup();
    const section = screen.getByRole('region', { name: 'Single link' });
    await user.selectOptions(within(section).getByLabelText('Field to add to Single link'), 'assignee');
    await user.click(within(section).getByRole('button', { name: 'Add field to Single link' }));
    expect(rowsOf('Single link')).toEqual(['key', 'summary', 'assignee']);
    await user.click(within(section).getByRole('button', { name: 'Remove Summary' }));
    expect(rowsOf('Single link')).toEqual(['key', 'assignee']);
  });

});

describe('FormatsPage saving', () => {
  it('saves both formats and says so', async () => {
    const calls = serve({
      'PUT /api/formats': (body) => json(200, { formats: body, notice: null }),
    });
    await open();
    const user = userEvent.setup();
    await user.click(within(screen.getByRole('region', { name: 'Single link' })).getByLabelText('Bold Key'));
    await user.click(screen.getByRole('button', { name: 'Save formats' }));
    expect(await screen.findByText('Formats saved.')).toBeTruthy();
    const put = calls.find((c) => c.method === 'PUT')!;
    const sent = put.body as { single: Format; list: Format };
    expect(sent.single.fields[0]?.bold).toBe(true);
    expect(sent.list.fields).toHaveLength(3);
  });

  it('shows a save refusal as a field error on the field it names', async () => {
    serve({
      'PUT /api/formats': () =>
        json(400, {
          status: 400,
          title: 'Invalid',
          code: 'InvalidSettings',
          message: 'The formats are not valid.',
          action: 'Fix the marked options.',
          fieldErrors: [{ path: 'list.fields[1].color', message: 'Use a color such as #0052CC.' }],
        }),
    });
    await open();
    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'Save formats' }));
    expect((await screen.findByRole('alert')).textContent).toContain('The formats are not valid.');
    const section = screen.getByRole('region', { name: 'List and table' });
    const bad = within(section).getByLabelText('Color of Summary');
    expect(bad.getAttribute('aria-invalid')).toBe('true');
    expect(bad.getAttribute('aria-describedby')).toBeTruthy();
    expect(within(section).getByText('Use a color such as #0052CC.')).toBeTruthy();
  });

});

describe('FormatsPage preview refusals, reset and load errors', () => {
  it('marks a field the live preview refuses and keeps the last good preview', async () => {
    let refuse = false;
    serve({
      'POST /api/formats/sample': (body) => {
        const sent = body as { format: Format };
        if (refuse && sent.format.kind === 'Single') {
          return json(400, {
            status: 400,
            title: 'Invalid',
            code: 'InvalidSettings',
            message: 'The format is not valid.',
            action: 'Fix it.',
            fieldErrors: [{ path: 'fields[0].color', message: 'Use a color such as #0052CC.' }],
          });
        }
        return json(200, { html: '<p>ok</p>', text: 'ok', shown: 1, cutNote: null });
      },
    });
    await open();
    const section = screen.getByRole('region', { name: 'Single link' });
    await within(section).findByTitle('Single link preview (HTML)');
    refuse = true;
    await userEvent.setup().type(within(section).getByLabelText('Color of Key'), 'red');
    const input = within(section).getByLabelText('Color of Key');
    await waitFor(() => expect(input.getAttribute('aria-invalid')).toBe('true'));
    expect(within(section).getAllByText('Use a color such as #0052CC.').length).toBeGreaterThan(0);
    expect(within(section).getByTitle('Single link preview (HTML)')).toBeTruthy();
  });

  it('resets one format to the server default', async () => {
    const reset = state();
    reset.formats.single.fields = [field('key')];
    const calls = serve({ 'POST /api/formats/Single/reset': () => json(200, reset) });
    await open();
    await userEvent.setup().click(screen.getByRole('button', { name: 'Reset Single link to the default' }));
    await waitFor(() => expect(rowsOf('Single link')).toEqual(['key']));
    expect(calls.some((c) => c.path === '/api/formats/Single/reset')).toBe(true);
  });

  it('shows the error when the formats cannot be loaded', async () => {
    serve({
      'GET /api/formats': () =>
        json(500, { status: 500, title: 'Internal', code: 'Internal', message: 'Formats unreadable.', action: 'Restart the app.' }),
    });
    render(
    <MemoryRouter initialEntries={['/formats']}>
      <FormatsPage />
    </MemoryRouter>,
  );
    expect((await screen.findByRole('alert')).textContent).toContain('Formats unreadable.');
  });
});
