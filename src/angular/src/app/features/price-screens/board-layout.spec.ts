import { describe, expect, it } from 'vitest';
import type { RowGroup, ScreenGroup } from './price-screen-rows';
import { boardLayout } from './board-layout';

/** A section of `count` rows — the rows' contents do not enter the layout. */
function section(group: ScreenGroup, count: number): RowGroup<{ kind: 'Gold' }> {
  return { group, rows: Array.from({ length: count }, () => ({ kind: 'Gold' as const })) };
}

const names = (columns: readonly (readonly RowGroup<{ kind: 'Gold' }>[])[]) =>
  columns.map((column) => column.map((s) => s.group));

/** A tenant's board as it stood on the TV that prompted this: has and four karats, twelve coins, silver, two notes. */
const tenantBoard = [
  section('gold', 5),
  section('coins', 12),
  section('silver', 1),
  section('currency', 2),
];

describe('boardLayout', () => {
  /**
   * In order, the best cut is gold and the coins against silver and the notes — eighteen lines beside five.
   * The short sections together against the long one is eleven beside thirteen.
   */
  it('puts the short sections together against the long one', () => {
    const layout = boardLayout(tenantBoard, false);

    expect(names(layout.columns)).toEqual([['gold', 'silver', 'currency'], ['coins']]);
  });

  it('keeps gold in the left column, where a customer looks first', () => {
    const layout = boardLayout([section('gold', 12), section('coins', 3)], false);

    expect(names(layout.columns)).toEqual([['gold'], ['coins']]);
  });

  it('sizes the type by the taller column: its height, its rules, and two columns across', () => {
    const layout = boardLayout(tenantBoard, false);

    // Twelve coins and their heading at 1.5em each, and the half-em gap under the section.
    expect(layout.ems).toBe(13 * 1.5 + 0.5);
    expect(layout.rules).toBe(13);
    expect(layout.span).toBe(2 * 20.5 + 3);
  });

  it('runs one column down a portrait screen, in the board’s order', () => {
    const layout = boardLayout(tenantBoard, true);

    expect(names(layout.columns)).toEqual([['gold', 'coins', 'silver', 'currency']]);
    expect(layout.span).toBe(20.5);
  });

  it('gives a single section one column rather than half a screen', () => {
    const layout = boardLayout([section('coins', 12)], false);

    expect(layout.columns).toHaveLength(1);
  });

  it('never sizes the type for fewer than four lines', () => {
    const layout = boardLayout([section('gold', 1)], false);

    expect(layout.ems).toBe(6);
  });
});
