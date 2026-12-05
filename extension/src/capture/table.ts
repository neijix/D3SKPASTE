// Row 43: the table under the right-click, joined from rows 40-42 (cells, columns, images).
// Every row is sent; the app cuts at its row limit and says so. Only the request size is refused here.
// sourceUrl stays null: the background sets it from the tab's top page (handler.ts).
import { MAX_REQUEST_BYTES, encodedSize } from '../messages';
import type { CapturedTable, TableCell, TableRow } from '../messages';
import { imageOf, readTableAt, type TableReading } from './cells';
import { gadgetTitle, nameEmptyHeaders, readProgress } from './columns';
import { imageRun, type ImageLoader } from './images';

const tooLarge = (win: Window): TableReading => ({ table: null, error: { code: 'TableTooLarge', origin: win.location.origin } });

/** Replaces each image placeholder by its run (alt text or embedded image) or drops it; text keeps its place. */
async function resolveImages(cell: TableCell, load: ImageLoader | undefined): Promise<void> {
  const resolved = await Promise.all(cell.runs.map(async (run) => {
    const img = imageOf.get(run);
    return img ? imageRun(img, load) : run;
  }));
  cell.runs = resolved.filter((r) => r !== null);
}

function setProgress(el: HTMLTableElement, rows: TableRow[]): void {
  Array.from(el.rows).forEach((tr, r) => {
    Array.from(tr.cells).forEach((td, c) => {
      const cell = rows[r]?.cells[c];
      if (cell) cell.progress = readProgress(td);
    });
  });
}

/** Reads, joins and size-checks one table; never throws for page content. */
export async function captureTable(target: Element | null, win: Window, load?: ImageLoader): Promise<TableReading> {
  const reading = readTableAt(target, true);
  if (reading.table === null) return { table: null, error: { code: 'NoTable', origin: win.location.origin } };
  const el = target!.closest('table') as HTMLTableElement;
  const rows = reading.table.rows;
  setProgress(el, rows);
  await Promise.all(rows.flatMap((row) => row.cells.map((cell) => resolveImages(cell, load))));
  const table: CapturedTable = { title: gadgetTitle(el), sourceUrl: null, rows: nameEmptyHeaders(rows) };
  return encodedSize(table) > MAX_REQUEST_BYTES ? tooLarge(win) : { table, error: null };
}
