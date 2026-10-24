import type { TrackedOrderLineDto, TrackedOrderListItemDto } from '@core/api/models';
import type { SortEvent, SortMeta } from 'primeng/api';

/** One piece of an order as the list shows it: a row of its own, under its order's merged cells. */
export interface PieceRow {
  order: TrackedOrderListItemDto;
  line: TrackedOrderLineDto;
}

/** The field the desk table groups its rows by — PrimeNG's `groupRowsBy`: an order's pieces share its cells. */
export const PIECE_GROUP = 'order.id';

/**
 * The orders of a page as rows of pieces, each order's pieces together and in its own order. The list still pages
 * orders, so a page never cuts one in two; an order always has a piece, and one without would draw no row.
 */
export const pieceRows = (orders: readonly TrackedOrderListItemDto[]): PieceRow[] =>
  orders.flatMap((order) => order.lines.map((line) => ({ order, line })));

/**
 * Every ticked piece after the list was read again — the phone's next page, a refresh for a new order, the desk's next
 * page — the ones on screen on their fresh rows. A piece not on screen keeps its tick: a refresh restarts the phone's
 * list at its first page and the desk shows one page, and sixty pieces ticked down the list must not quietly become
 * twenty-five. The server passes over a piece no longer open and says how many.
 */
export const keepTicks = (
  ticked: readonly PieceRow[],
  orders: readonly TrackedOrderListItemDto[],
): PieceRow[] => {
  const rows = new Map(pieceRows(orders).map((row) => [row.line.id, row]));
  return ticked.map((row) => rows.get(row.line.id) ?? row);
};

/**
 * The column the list is sorted by, from a grouped table's sort. PrimeNG sorts a grouped table by its group first — the
 * column clicked comes after it, and the group alone when no column was — for a sort done in the browser. The server
 * already keeps an order's pieces together and sorts orders only by the columns it declares, so it gets the column, or
 * nothing.
 */
export const sortOfOrders = (
  event: SortEvent & { multisortmeta?: SortMeta[] },
): SortMeta | null => {
  const sort = event.multisortmeta?.at(-1) ?? event;
  return sort.field && sort.field !== PIECE_GROUP
    ? { field: sort.field, order: sort.order ?? 1 }
    : null;
};
