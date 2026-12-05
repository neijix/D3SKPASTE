import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import type { TableCell, TableRow } from '../../messages';
import { dashboardUrl, gadgetTitle, nameEmptyHeaders, readProgress } from './index';

function html(markup: string): Document {
  return new DOMParser().parseFromString(`<!doctype html><html><head><title>Dash</title></head><body>${markup}</body></html>`, 'text/html');
}
const cellOf = (markup: string): Element => html(`<table><tr><td id="c">${markup}</td></tr></table>`).getElementById('c')!;

describe('readProgress', () => {
  it('reads a progress element against its max', () => {
    expect(readProgress(cellOf('<progress value="3" max="4"></progress>'))).toBe(75);
  });
  it('reads a progressbar role with aria values', () => {
    expect(readProgress(cellOf('<div role="progressbar" aria-valuenow="40" aria-valuemin="0" aria-valuemax="200"></div>'))).toBe(20);
  });
  it('reads a width percentage inside a bar track', () => {
    expect(readProgress(cellOf('<div class="progress-track"><span style="width: 60%"></span></div>'))).toBe(60);
  });
  it('clamps to 0-100 and rounds', () => {
    expect(readProgress(cellOf('<progress value="150" max="100"></progress>'))).toBe(100);
    expect(readProgress(cellOf('<progress value="1" max="3"></progress>'))).toBe(33);
  });
  it('is null without a bar, or with a bar that has no usable value', () => {
    expect(readProgress(cellOf('plain text 60%'))).toBeNull();
    expect(readProgress(cellOf('<progress></progress>'))).toBeNull();
    expect(readProgress(cellOf('<div role="progressbar" aria-valuenow="x"></div>'))).toBeNull();
  });
  it('ignores a bar hidden from the page', () => {
    expect(readProgress(cellOf('<progress value="1" max="2" hidden></progress>'))).toBeNull();
  });
});

const cell = (text: string, over: Partial<TableCell> = {}): TableCell => ({
  runs: text ? [{ kind: 'Text', text }] : [], isHeader: false, progress: null, colSpan: 1, rowSpan: 1, ...over,
});
const row = (...cells: TableCell[]): TableRow => ({ cells });
const head = (text: string): TableCell => cell(text, { isHeader: true });

describe('nameEmptyHeaders', () => {
  it('names an empty header "Progress" when its column holds progress bars', () => {
    const out = nameEmptyHeaders([row(head('Key'), head('')), row(cell('A-1'), cell('', { progress: 40 })), row(cell('A-2'), cell('', { progress: 90 }))]);
    expect(out[0]!.cells[1]!.runs).toEqual([{ kind: 'Text', text: 'Progress' }]);
  });
  it('names an empty header "%" when the column is all percentages', () => {
    const out = nameEmptyHeaders([row(head('Key'), head('')), row(cell('A-1'), cell('40%')), row(cell('A-2'), cell('100 %'))]);
    expect(out[0]!.cells[1]!.runs[0]!.text).toBe('%');
  });
  it('keeps named headers and leaves other empty columns empty', () => {
    const rows = [row(head('Done'), head('')), row(cell('x', { progress: 5 }), cell('text'))];
    const out = nameEmptyHeaders(rows);
    expect(out[0]!.cells[0]!.runs[0]!.text).toBe('Done');
    expect(out[0]!.cells[1]!.runs).toEqual([]);
  });
  it('does not mutate its input', () => {
    const rows = [row(head('')), row(cell('', { progress: 1 }))];
    nameEmptyHeaders(rows);
    expect(rows[0]!.cells[0]!.runs).toEqual([]);
  });
  it('counts columns by span, so a spanned header shifts the next one', () => {
    const rows = [row(cell('Name', { isHeader: true, colSpan: 2 }), head('')), row(cell('a'), cell('b'), cell('', { progress: 10 }))];
    expect(nameEmptyHeaders(rows)[0]!.cells[1]!.runs[0]!.text).toBe('Progress');
  });
});

describe('gadgetTitle', () => {
  it('reads the title of the enclosing gadget', () => {
    const doc = html('<div class="dashboard-item-frame"><div class="dashboard-item-header"><h3 class="dashboard-item-title"> Sprint  progress </h3></div><table id="t"></table></div>');
    expect(gadgetTitle(doc.getElementById('t')!)).toBe('Sprint progress');
  });
  it('falls back to the page heading or title of a gadget frame', () => {
    expect(gadgetTitle(html('<h1>Open bugs</h1><table id="t"></table>').getElementById('t')!)).toBe('Open bugs');
    expect(gadgetTitle(html('<table id="t"></table>').getElementById('t')!)).toBe('Dash');
  });
  it('is null when nothing names the table', () => {
    const doc = new DOMParser().parseFromString('<table id="t"></table>', 'text/html');
    expect(gadgetTitle(doc.getElementById('t')!)).toBeNull();
  });
});

describe('dashboardUrl', () => {
  it('is the document address without a fragment', () => {
    const doc = html('');
    Object.defineProperty(doc, 'URL', { value: 'https://jira.example.com/jira/secure/Dashboard.jspa?selectPageId=1#x' });
    expect(dashboardUrl(doc)).toBe('https://jira.example.com/jira/secure/Dashboard.jspa?selectPageId=1');
  });
  it('is null for a non-http address', () => {
    const doc = html('');
    Object.defineProperty(doc, 'URL', { value: 'about:blank' });
    expect(dashboardUrl(doc)).toBeNull();
  });
});

describe('gadget test page', () => {
  it('yields the title, the bars and the names of both empty headers', () => {
    const doc = new DOMParser().parseFromString(readFileSync('test-pages/columns/gadget.html', 'utf8'), 'text/html');
    const table = doc.getElementById('t')!;
    expect(gadgetTitle(table)).toBe('Sprint progress');
    const rows = [...table.querySelectorAll('tr')].map((tr): TableRow => ({
      cells: [...tr.children].map((td): TableCell => ({
        runs: td.textContent ? [{ kind: 'Text', text: td.textContent }] : [], isHeader: td.tagName === 'TH', progress: readProgress(td), colSpan: 1, rowSpan: 1,
      })),
    }));
    expect(rows.map((r) => r.cells[1]!.progress)).toEqual([null, 60, 25]);
    const named = nameEmptyHeaders(rows)[0]!.cells.map((c) => c.runs[0]?.text);
    expect(named).toEqual(['Key', 'Progress', '%']);
  });
});
