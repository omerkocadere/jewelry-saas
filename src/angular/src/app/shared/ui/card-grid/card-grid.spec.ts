import { splitColumns, wideColumns } from './card-grid';

/**
 * The rule these two encode, in one line: a row of tiles either fits on one line or splits evenly,
 * and never leaves a single tile alone on a second line.
 *
 * Worth pinning because the counts are dynamic — a tenant with no silver drops a tile, one whose
 * inventory half is still loading drops another — so the case that regresses is never the one on
 * screen while the change is being made.
 */
describe('card grid columns', () => {
  it('never leaves one tile alone on a row', () => {
    for (let count = 1; count <= 8; count++) {
      for (const columns of [splitColumns(count), wideColumns(count)]) {
        const lastRow = count % columns;

        // A remainder of 1 is the straggler, and it only counts as one when a row was actually
        // wrapped — a single tile in total is a full row by itself.
        expect(lastRow === 1 && count > columns).toBe(false);
      }
    }
  });

  it('splits an even row down the middle', () => {
    expect(splitColumns(6)).toBe(3);
    expect(splitColumns(8)).toBe(4);
  });

  it('keeps three on one line rather than splitting them two and one', () => {
    expect(splitColumns(3)).toBe(3);
    expect(wideColumns(3)).toBe(3);
  });

  it('gives four their own line once there is room for it, and six not until later', () => {
    expect(splitColumns(4)).toBe(2);
    expect(wideColumns(4)).toBe(4);
    expect(wideColumns(6)).toBe(3);
  });

  it('rounds an odd split up, so the fuller row is the first one', () => {
    expect(splitColumns(5)).toBe(3);
    expect(splitColumns(7)).toBe(4);
  });
});
