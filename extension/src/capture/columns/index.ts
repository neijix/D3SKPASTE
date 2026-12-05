// Row 41: what a table's columns and frame say beyond their cells: progress bars as a 0-100 value,
// names for empty headers, the gadget title and the dashboard address.
import type { CellRun, TableCell, TableRow } from '../../messages';

const clampPercent = (n: number): number => Math.round(Math.min(100, Math.max(0, n)));

function number(value: string | null): number | null {
  if (value === null || value.trim() === '') return null;
  const n = Number(value);
  return Number.isFinite(n) ? n : null;
}

function isHidden(el: Element, root: Element): boolean {
  for (let node: Element | null = el; node; node = node === root ? null : node.parentElement) {
    const style = node.getAttribute('style') ?? '';
    if (node.hasAttribute('hidden') || /display\s*:\s*none|visibility\s*:\s*hidden/i.test(style)) return true;
  }
  return false;
}

/** Fraction of a value inside its range as 0-100, or null when the range is unusable. */
function ratio(value: number | null, min: number, max: number): number | null {
  if (value === null || max <= min) return null;
  return clampPercent(((value - min) / (max - min)) * 100);
}

function fromBar(bar: Element): number | null {
  if (bar instanceof HTMLProgressElement || bar.tagName === 'PROGRESS') {
    return ratio(number(bar.getAttribute('value')), 0, number(bar.getAttribute('max')) ?? 1);
  }
  return ratio(
    number(bar.getAttribute('aria-valuenow')),
    number(bar.getAttribute('aria-valuemin')) ?? 0,
    number(bar.getAttribute('aria-valuemax')) ?? 100,
  );
}

function fromWidth(track: Element): number | null {
  for (const inner of track.querySelectorAll('[style]')) {
    const m = /(?:^|;)\s*width\s*:\s*(\d+(?:\.\d+)?)\s*%/i.exec(inner.getAttribute('style') ?? '');
    if (m?.[1] !== undefined) return clampPercent(Number(m[1]));
  }
  return null;
}

/** The progress bar in a cell as 0-100, or null when the cell has none that can be read. */
export function readProgress(cell: Element): number | null {
  for (const bar of cell.querySelectorAll('progress, [role="progressbar"]')) {
    if (isHidden(bar, cell)) continue;
    const value = fromBar(bar);
    if (value !== null) return value;
  }
  for (const track of cell.querySelectorAll('[class*="progress" i], [class*="graph" i]')) {
    if (isHidden(track, cell)) continue;
    const value = fromWidth(track);
    if (value !== null) return value;
  }
  return null;
}

const cellText = (c: TableCell): string => c.runs.map((r: CellRun) => r.text).join('').trim();
const PERCENT = /^\d+(?:[.,]\d+)?\s*%$/;

function columnOf(row: TableRow, cell: TableCell): number {
  let col = 0;
  for (const c of row.cells) {
    if (c === cell) return col;
    col += Math.max(1, c.colSpan);
  }
  return col;
}

function cellsAtColumn(row: TableRow, col: number): TableCell[] {
  let at = 0;
  for (const c of row.cells) {
    const span = Math.max(1, c.colSpan);
    if (col >= at && col < at + span) return [c];
    at += span;
  }
  return [];
}

function nameFor(dataCells: TableCell[]): string | null {
  if (dataCells.length === 0) return null;
  if (dataCells.some((c) => c.progress !== null)) return 'Progress';
  const filled = dataCells.map(cellText).filter((t) => t !== '');
  return filled.length > 0 && filled.every((t) => PERCENT.test(t)) ? '%' : null;
}

/** Names empty header cells by the detected type of their column; named headers stay. Returns new rows. */
export function nameEmptyHeaders(rows: TableRow[]): TableRow[] {
  let headerRows = 0;
  while (headerRows < rows.length && rows[headerRows]!.cells.length > 0 && rows[headerRows]!.cells.every((c) => c.isHeader)) headerRows++;
  const data = rows.slice(headerRows);
  return rows.map((row, index) => {
    if (index >= headerRows) return row;
    return {
      cells: row.cells.map((cell) => {
        if (cellText(cell) !== '' || cell.runs.length > 0 || cell.colSpan > 1) return cell;
        const name = nameFor(data.flatMap((r) => cellsAtColumn(r, columnOf(row, cell))));
        return name === null ? cell : { ...cell, runs: [{ kind: 'Text' as const, text: name }] };
      }),
    };
  });
}

const squash = (s: string | null | undefined): string => (s ?? '').replace(/\s+/g, ' ').trim();

/** The title of the gadget around a table, else the frame's heading or title; null when nothing names it. */
export function gadgetTitle(table: Element): string | null {
  const frame = table.closest('.dashboard-item-frame, .gadget, [id^="gadget-"]');
  const inFrame = frame?.querySelector('.dashboard-item-title, .gadget-title, h3, h2');
  const title = squash(inFrame?.textContent) || squash(table.ownerDocument.querySelector('h1, h2')?.textContent) || squash(table.ownerDocument.title);
  return title === '' ? null : title;
}

/** The address of the dashboard page the table is on, without a fragment; null when it is not http(s). */
export function dashboardUrl(doc: Document): string | null {
  let url: URL;
  try {
    url = new URL(doc.URL);
  } catch {
    return null;
  }
  if (url.protocol !== 'https:' && url.protocol !== 'http:') return null;
  url.hash = '';
  return url.href;
}
