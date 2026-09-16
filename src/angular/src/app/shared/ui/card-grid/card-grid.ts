import { computed, Directive, input } from '@angular/core';

/**
 * Columns at the `lg` step: half the tiles per row, rounded up.
 *
 * Three or fewer stay on one line instead — a third of a `lg` viewport is 235px of tile, and "half
 * of three" is two-and-one, which is the straggler this avoids everywhere else.
 */
export function splitColumns(count: number): number {
  return count <= 3 ? count : Math.ceil(count / 2);
}

/**
 * Columns at the `xl` step, where four tiles already fit on one line and six still do not.
 *
 * The threshold is measured: at 1280px the row is 992px wide, which is 248px a tile at four and
 * 149px at six — and 149px does not hold "1.824,86 gr" beside its icon. Six wait for `2xl`, where
 * they get 195px each, verified to fit on one line.
 */
export function wideColumns(count: number): number {
  return count <= 4 ? count : splitColumns(count);
}

/**
 * A row of metric tiles: every card on one line where they fit, and an even split where they don't —
 * never one straggler alone on a second line.
 *
 * **Why a directive and not a class string.** The rule depends on how many tiles there are, and the
 * count is dynamic on every row that uses it: the pulse strip drops its baselines before the first
 * sale, the twelve-month row drops silver and the average-days card, the inventory row drops silver
 * and fixed-cost, and the day summary shows one earnings tile per unit the period earned in. A fixed `lg:grid-cols-3` is right for six tiles and wrong for four — it
 * puts three up and one below, which is the exact thing this exists to prevent. So the column count
 * has to follow the tile count, and that is a computation, not a class.
 *
 * **Why not `auto-fill`/`auto-fit`.** Those pack in whatever happens to fit, which for six tiles on
 * a laptop was five and a lonely sixth. They optimise for using the width; a reader wants the rows
 * balanced. `flex-wrap` with `flex-1` was worse still — the straggler stretched across the full
 * width and read as a different, more important card.
 *
 * The two custom properties are the only dynamic part; the breakpoints stay static Tailwind classes
 * so the compiler can see them.
 */
@Directive({
  selector: '[appCardGrid]',
  host: {
    class:
      'grid gap-4 grid-cols-1 sm:grid-cols-2 ' +
      'lg:grid-cols-[repeat(var(--card-grid-split),minmax(0,1fr))] ' +
      'xl:grid-cols-[repeat(var(--card-grid-wide),minmax(0,1fr))] ' +
      '2xl:grid-cols-[repeat(var(--card-grid-all),minmax(0,1fr))]',
    '[style.--card-grid-split]': 'split()',
    '[style.--card-grid-wide]': 'wide()',
    '[style.--card-grid-all]': 'count()',
  },
})
export class CardGrid {
  /** How many tiles the row holds. */
  readonly count = input.required<number>({ alias: 'appCardGrid' });

  protected readonly split = computed(() => splitColumns(this.count()));

  protected readonly wide = computed(() => wideColumns(this.count()));
}
