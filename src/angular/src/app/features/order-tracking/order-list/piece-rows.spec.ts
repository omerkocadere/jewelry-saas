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
  // The phone's next page and a refresh for a new order bring new objects: a tick stays while its piece is listed.
  it('keeps the ticks whose piece is still listed, on the fresh rows, and lets go of the rest', () => {
    const before = pieceRows([order(7, [71, 72]), order(8, [81])]);
    const ticked = [before[1], before[2]];
    const after = [order(7, [71, 72]), order(9, [91])];

    const kept = keepTicks(ticked, after);

    expect(kept.map((row) => row.line.id)).toEqual([72]);
    expect(kept[0].order).toBe(after[0]);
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
