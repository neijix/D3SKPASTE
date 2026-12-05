import type { BridgeTableError, CapturedTable, CellRun, TableCell, TableRow } from '../../messages';

/** Placeholder runs of images, in document position; the caller resolves them (row 42) or drops them. */
export const imageOf = new WeakMap<CellRun, HTMLImageElement>();

export type TableReading = { table: CapturedTable; error: null } | { table: null; error: BridgeTableError };

const IGNORED_TAGS = new Set(['SCRIPT', 'STYLE', 'NOSCRIPT', 'TEMPLATE', 'SVG', 'CANVAS', 'IFRAME', 'OBJECT', 'EMBED', 'HEAD']);

const noTable = (): TableReading => ({ table: null, error: { code: 'NoTable', origin: null } });

function isHidden(el: Element): boolean {
  if (el.hasAttribute('hidden')) return true;
  const view = el.ownerDocument.defaultView;
  if (view === null) return false;
  const style = view.getComputedStyle(el);
  return style.display === 'none' || style.visibility === 'hidden' || style.visibility === 'collapse';
}

/** An absolute http(s) link, or null: other schemes and unparsable values are never kept. */
function absoluteHref(a: Element): string | null {
  const raw = a.getAttribute('href');
  if (raw === null || raw.trim() === '') return null;
  try {
    const url = new URL(raw.trim(), a.ownerDocument.baseURI);
    return url.protocol === 'http:' || url.protocol === 'https:' ? url.href : null;
  } catch {
    return null;
  }
}

/** Visible text of a node, whitespace not collapsed yet. Hidden and non-content elements give nothing. */
function visibleText(node: Node): string {
  if (node.nodeType === Node.TEXT_NODE) return node.textContent ?? '';
  if (node.nodeType !== Node.ELEMENT_NODE) return '';
  const el = node as Element;
  if (IGNORED_TAGS.has(el.tagName.toUpperCase()) || isHidden(el)) return '';
  if (el.tagName === 'BR') return ' ';
  let out = '';
  for (const child of Array.from(el.childNodes)) out += visibleText(child);
  return out;
}

const collapse = (s: string): string => s.replace(/\s+/g, ' ');

function cellRuns(cell: Element, withImages: boolean): CellRun[] {
  // Pieces keep their edge spaces until the end, so `a <b>b</b>` stays one phrase.
  const pieces: { link: string | null; text: string; img?: HTMLImageElement }[] = [];
  const walk = (node: Node, link: string | null): void => {
    if (node.nodeType === Node.TEXT_NODE) {
      pieces.push({ link, text: node.textContent ?? '' });
      return;
    }
    if (node.nodeType !== Node.ELEMENT_NODE) return;
    const el = node as Element;
    if (IGNORED_TAGS.has(el.tagName.toUpperCase()) || isHidden(el)) return;
    if (el.tagName === 'IMG') {
      if (withImages) pieces.push({ link: null, text: '', img: el as HTMLImageElement });
      return;
    }
    if (el.tagName === 'BR') {
      pieces.push({ link, text: ' ' });
      return;
    }
    if (el.tagName === 'A' && link === null) {
      const href = absoluteHref(el);
      if (href !== null) {
        pieces.push({ link: href, text: collapse(visibleText(el)) });
        return;
      }
    }
    for (const child of Array.from(el.childNodes)) walk(child, link);
  };
  for (const child of Array.from(cell.childNodes)) walk(child, null);

  const runs: CellRun[] = [];
  for (const p of pieces) {
    if (p.img) {
      const placeholder: CellRun = { kind: 'Image', text: '', imageData: null };
      imageOf.set(placeholder, p.img);
      runs.push(placeholder);
      continue;
    }
    const last = runs[runs.length - 1];
    if (p.link === null && last?.kind === 'Text') last.text += collapse(p.text);
    else if (p.link === null) runs.push({ kind: 'Text', text: collapse(p.text) });
    else runs.push({ kind: 'Link', text: p.text, href: p.link });
  }
  // Trim the edges of the whole cell and of each run, dropping runs that end up empty.
  const kept: CellRun[] = [];
  for (const r of runs) {
    const text = r.text.trim();
    if (r.kind === 'Image') kept.push(r);
    else if (text !== '') kept.push({ ...r, text });
  }
  return kept;
}

const span = (cell: Element, name: string): number => {
  const n = Number.parseInt(cell.getAttribute(name) ?? '', 10);
  return Number.isFinite(n) && n >= 1 ? Math.min(n, 1000) : 1;
};

function readCell(cell: Element, inHead: boolean, withImages: boolean): TableCell {
  return {
    runs: cellRuns(cell, withImages),
    isHeader: cell.tagName === 'TH' || inHead,
    progress: null,
    colSpan: span(cell, 'colspan'),
    rowSpan: span(cell, 'rowspan'),
  };
}

const width = (row: TableRow): number => row.cells.reduce((sum, c) => sum + c.colSpan, 0);

/** The nearest table to the right-clicked element, as structured cells; no table is a typed error. */
export function readTableAt(target: Element | null, withImages = false): TableReading {
  const el = target?.closest('table') ?? null;
  if (el === null) return noTable();
  const rows: TableRow[] = Array.from((el as HTMLTableElement).rows).map((tr) => {
    const inHead = tr.parentElement?.tagName === 'THEAD';
    return { cells: Array.from(tr.cells).map((c) => readCell(c, inHead, withImages)) };
  });
  const widest = rows.reduce((max, r) => Math.max(max, width(r)), 0);
  for (const row of rows) {
    const isHeaderRow = row.cells.length > 0 && row.cells.every((c) => c.isHeader);
    if (!isHeaderRow) continue;
    for (let missing = widest - width(row); missing > 0; missing--) {
      row.cells.push({ runs: [], isHeader: true, progress: null, colSpan: 1, rowSpan: 1 });
    }
  }
  return { table: { title: null, sourceUrl: null, rows }, error: null };
}
