import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { beforeEach, describe, expect, it } from 'vitest';
import { captureTable } from './table';

function load(name: string): void {
  document.body.innerHTML = readFileSync(resolve(process.cwd(), 'test-pages', 'frames', `${name}.html`), 'utf8');
}

const never = async () => null;

describe('captureTable', () => {
  beforeEach(() => {
    document.head.innerHTML = '';
    document.body.innerHTML = '';
  });

  it('joins cells, progress, header names, images, title and source', async () => {
    load('dashboard');
    const r = await captureTable(document.getElementById('t'), window, never);
    if (r.table === null) throw new Error(r.error.code);
    expect(r.table.title).toBe('Open bugs');
    expect(r.table.sourceUrl).toBeNull();
    const [head, one, two] = r.table.rows;
    expect(head!.cells.map((c) => c.runs[0]?.text)).toEqual(['Key', 'Progress', '%']);
    expect(one!.cells[1]!.progress).toBe(40);
    expect(one!.cells[0]!.runs[0]!.kind).toBe('Link');
    const kinds = two!.cells[1]!.runs.map((x) => x.kind);
    expect(kinds).toEqual(['Text', 'Image']);
    expect(two!.cells[1]!.runs[0]!.text).toBe('Priority: High');
    expect(two!.cells[1]!.runs[1]!.imageData).toMatch(/^data:image\/png;base64,/);
  });

  it('gives NoTable when the target is not in a table', async () => {
    load('dashboard');
    const r = await captureTable(document.getElementById('outside'), window, never);
    expect(r.error).toMatchObject({ code: 'NoTable' });
  });

  it('sends a 600-row small table whole; the app cuts it', async () => {
    const rows = Array.from({ length: 600 }, (_, i) => `<tr><td>${i}</td></tr>`).join('');
    document.body.innerHTML = `<table id="big">${rows}</table>`;
    const r = await captureTable(document.getElementById('big'), window, never);
    expect(r.table?.rows).toHaveLength(600);
  });

  it('refuses with TableTooLarge and the frame origin when the table would pass 1 MiB', async () => {
    const cell = 'x'.repeat(10_000);
    const rows = Array.from({ length: 200 }, () => `<tr><td>${cell}</td><td>${cell}</td></tr>`).join('');
    document.body.innerHTML = `<table id="fat">${rows}</table>`;
    const r = await captureTable(document.getElementById('fat'), window, never);
    expect(r.table).toBeNull();
    expect(r.error).toEqual({ code: 'TableTooLarge', origin: window.location.origin });
  });
});
