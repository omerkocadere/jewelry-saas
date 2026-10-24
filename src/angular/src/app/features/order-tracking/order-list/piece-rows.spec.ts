import type { TrackedOrderLineDto, TrackedOrderListItemDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { keepTicks, PIECE_GROUP, pieceRows, sortOfOrders } from './piece-rows';

const order = (id: number, lineIds: number[]): TrackedOrderListItemDto =>
  ({
    id,
    lines: lineIds.map((lineId) => ({ id: lineId }) as TrackedOrderLineDto),
  }) as TrackedOrderListItemDto;

describe('pieceRows', () => {
  it('makes one row per piece, in the orders’ and the pieces’ own order', () => {
    const rows = pieceRows([order(7, [71, 72]), order(8, [81])]);

    expect(rows.map((row) => [row.order.id, row.line.id])).toEqual([
      [7, 71],
      [7, 72],
      [8, 81],
    ]);
  });

  it('makes no row for an order without a piece', () => {
    expect(pieceRows([order(9, [])])).toEqual([]);
  });
});

describe('keepTicks', () => {
  // A refresh restarts the phone's list at page one, and the desk shows one page: a tick off screen stays.
  it('keeps every tick, the ones on screen on the fresh rows', () => {
    const before = pieceRows([order(7, [71, 72]), order(8, [81])]);
    const ticked = [before[1], before[2]];
    const after = [order(7, [71, 72]), order(9, [91])];

    const kept = keepTicks(ticked, after);

    expect(kept.map((row) => row.line.id)).toEqual([72, 81]);
    expect(kept[0].order).toBe(after[0]);
    expect(kept[1]).toBe(before[2]);
  });
});

describe('sortOfOrders', () => {
  // PrimeNG's rowspan grouping sorts by the group first; the server keeps an order's pieces together already.
  it('passes on the column the user sorted by, without the group PrimeNG put in front of it', () => {
    expect(
      sortOfOrders({
        multisortmeta: [
          { field: PIECE_GROUP, order: 1 },
          { field: 'total', order: -1 },
        ],
      }),
    ).toEqual({ field: 'total', order: -1 });
  });

  it('passes on a plain column sort as it is', () => {
    expect(sortOfOrders({ field: 'number', order: 1 })).toEqual({ field: 'number', order: 1 });
  });

  it('answers nothing for a sort by the group alone — no column was chosen', () => {
    expect(sortOfOrders({ field: PIECE_GROUP, order: 1 })).toBeNull();
  });
});
