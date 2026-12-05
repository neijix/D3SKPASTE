import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { beforeEach, describe, expect, it } from 'vitest';
import { readTableAt } from './read';

function load(name: string): void {
  document.body.innerHTML = readFileSync(resolve(process.cwd(), 'test-pages', 'cells', `${name}.html`), 'utf8');
}

function table(id: string) {
  const r = readTableAt(document.getElementById(id));
  if (r.table === null) throw new Error(`no table: ${r.error.code}`);
  return r.table;
}

describe('cells capture', () => {
  beforeEach(() => {
    document.head.innerHTML = '';
    document.body.innerHTML = '';
  });

  it('reads text and link runs with absolute links, flags and spans', () => {
    load('basic');
    const t = table('k');
    expect(t.rows).toHaveLength(3);
    expect(t.rows[0]!.cells.map((c) => c.isHeader)).toEqual([true, true]);
    expect(t.rows[0]!.cells[1]!.colSpan).toBe(2);
    const body = t.rows[1]!.cells;
    expect(body[0]!.isHeader).toBe(false);
    expect(body[0]!.runs).toEqual([{ kind: 'Link', text: 'ABC-1', href: new URL('/browse/ABC-1', document.baseURI).href }]);
    expect(body[1]!.runs).toEqual([
      { kind: 'Text', text: 'Fix the thing' },
      { kind: 'Link', text: 'see here', href: 'https://other.example.com/x?a=1&b=2' },
      { kind: 'Text', text: 'now' },
    ]);
    expect(body[2]!.rowSpan).toBe(2);
    expect(body[0]!.progress).toBeNull();
  });

  it('ignores hidden elements, scripts, styles, svg and unsafe links', () => {
    load('basic');
    const cells = table('k').rows[2]!.cells;
    expect(cells[0]!.runs).toEqual([{ kind: 'Text', text: 'bad' }]);
    expect(cells[1]!.runs).toEqual([{ kind: 'Text', text: 'Plain' }]);
  });

  it('takes the nearest table to the target', () => {
    load('nested');
    const inner = table('deep');
    expect(inner.rows).toHaveLength(2);
    expect(inner.rows[1]!.cells[0]!.runs[0]!.text).toBe('deep');
    expect(table('outer').rows[0]!.cells[0]!.runs[0]!.text).toBe('Outer');
  });

  it('answers NoTable when the target is not in a table or missing', () => {
    load('nested');
    expect(readTableAt(document.getElementById('para'))).toEqual({ table: null, error: { code: 'NoTable', origin: null } });
    expect(readTableAt(null).error?.code).toBe('NoTable');
  });

  it('pads a header row to the widest row', () => {
    load('ragged');
    const t = readTableAt(document.querySelector('td')).table!;
    const head = t.rows[0]!.cells;
    expect(head).toHaveLength(4);
    expect(head.map((c) => c.isHeader)).toEqual([true, true, true, true]);
    expect(head[3]!.runs).toEqual([]);
    expect(head[3]!.colSpan).toBe(1);
    expect(t.rows[1]!.cells).toHaveLength(4);
  });
});

describe('cells capture, images in document order', () => {
  const kinds = (html: string): string[] => {
    document.body.innerHTML = `<table id="k"><tr><td>${html}</td></tr></table>`;
    const r = readTableAt(document.getElementById('k'), true);
    if (r.table === null) throw new Error('no table');
    return r.table.rows[0]!.cells[0]!.runs.map((x) => (x.kind === 'Image' ? 'img' : x.text));
  };

  it('keeps an icon before its text', () => {
    expect(kinds('<img src="a.png"> High')).toEqual(['img', 'High']);
  });

  it('keeps text, icon, text apart in order', () => {
    expect(kinds('Before <img src="a.png"> after')).toEqual(['Before', 'img', 'after']);
  });

  it('skips hidden images and gives no image runs unless asked', () => {
    expect(kinds('<img hidden src="a.png">x')).toEqual(['x']);
    document.body.innerHTML = '<table id="k"><tr><td><img src="a.png">x</td></tr></table>';
    expect(readTableAt(document.getElementById('k')).table!.rows[0]!.cells[0]!.runs).toHaveLength(1);
  });
});
