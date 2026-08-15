import type { SalesReportDto, TenantReportDto } from '@core/api/models';
import { computeCoverage } from './stock-coverage';

/**
 * The dashboard's answer to "is there anything I need to do right now" — the one question a jeweler
 * opens this page with.
 *
 * **Nothing here is new information.** Every item is a reading of a card further down the page. The
 * value is not the detection, it is the *collection*: the signals were spread across the alert
 * strip, the supply table, the stock-age panel and the ranking table, and assembling them into a
 * priority order was work the reader did in their head, on every visit, from memory.
 *
 * **One currency: months.** Every ranked item is "how long until this costs you", which is absolute,
 * comparable between categories, and already on screen in the supply table. The obvious second
 * source — the ranking table's share-based `stockAction` verdict — is deliberately *not* folded in.
 * A share is scale-free and a coverage figure is not, so the two disagree by construction: Bilezik
 * reads a perfectly proportioned 20.9% of the case and 1.16 months of cover at the same time. Both
 * are true, and a list that mixed them would reproduce exactly the contradiction this list exists to
 * resolve. Share belongs where it can be read against its own column; time belongs here.
 *
 * **No forecast.** "Where are we heading if this keeps up" was measured and refused: fitted on the
 * daily series, the trend's slope changes sign with the window (+2.011 g/day over 30 days, −1.049
 * over 73), every 95% interval covers zero, R² lands between 0.010 and 0.044, and the six-month
 * extrapolation reaches −2,669 grams. When the slope's interval stops covering zero the line is
 * earned; until then a rate with its window is the honest forward view.
 *
 * Every threshold on this page — this file's and the others' — is catalogued in
 * `docs/DASHBOARD-THRESHOLDS.md`, marked for whether it rests on anything checkable. Nine of the
 * thirteen do not.
 */

/** What kind of thing needs doing. The strip turns each into one sentence and one icon. */
export type TodoKind = 'runningOut' | 'slowdown' | 'stalled' | 'deadStock' | 'overstocked';

/** Which section of the page explains the item — the row's link scrolls there. */
export type TodoTarget = 'stock' | 'sales';

export interface TodoItem {
  kind: TodoKind;
  /** The category this is about, or null where the item is about the shop as a whole. */
  label: string | null;
  /** Raw figures for the sentence. Unformatted on purpose — the strip owns the locale. */
  params: Record<string, number>;
  target: TodoTarget;
}


/**
 * Recent sales below which a category's coverage is noise rather than a warning.
 *
 * `computeCoverage` applies no floor, and it should not — the supply table is a full listing and a
 * one-sale category belongs in it. A ranked priority list is the opposite kind of surface: Alyans,
 * holding no stock against a single sale in the window, computes to zero months of cover and would
 * take the top slot from a category that genuinely empties next week. The list is uncapped
 * ({@link buildTodoList}), so nothing further down pushes that row off — but it still opens the
 * urgent group, which is the position this floor exists to protect. Same reasoning as
 * `stock-action.ts`'s own `MIN_SALES`, at the shorter window this rate is measured over.
 */
const MIN_RECENT_SALES = 5;

/**
 * Share of active stock in the oldest age band past which it stops being a tail and starts being a
 * problem.
 *
 * **This rule is blind for a shop's first six months, and that is why {@link stalled} exists.** The
 * band it reads is 181+ days, so a tenant whose oldest piece is 71 days old cannot trip it however
 * bad its stock is — the same class of mistake as dividing a 73-day-old shop's sales by 90 days.
 * Kept because it is the only *aggregate* ageing signal there is; it simply cannot be the only one.
 */
const DEAD_STOCK_SHARE = 0.2;

/**
 * How many sales a stalled category had to *miss* before its silence is evidence of anything.
 *
 * The figure is an expectation, not a count: if this shop's sales landed in proportion to the shelf
 * space each category occupies, a category holding share `p` of the case would have taken about
 * `p × (everything sold in the window)` pieces. Selling none of them is only informative when that
 * expectation was worth something.
 *
 * **This one test replaces two that both failed on the same tenant.** The first pair guarded on the
 * window being several times the shop's mean days-to-sell, and on the category holding at least 2%
 * of the case. Measured against a real 16-product shop with three sales to its name, both passed
 * and all seven of its categories were declared dead stock: the mean was 2.7 days (so any window
 * looks long), and one piece out of sixteen is 6% of the case (so any pile looks big). Neither
 * threshold was measuring the thing that matters, which is whether a sale was ever likely.
 *
 * Five rather than three: treating arrivals as Poisson, an expectation of 3 leaves a 5% chance of
 * seeing zero by luck, which across ten categories is a coin flip on at least one false alarm every
 * time the page loads. Five drops it under 1% per category. Jewelry demand is lumpier than Poisson,
 * so the real rate is worse than that — a conservative bar is the right side to err on for a line
 * at the top of the screen.
 */
const STALLED_EXPECTED_SALES = 5;

/** A month selling below this fraction of the preceding quarter's pace is slowing, not fluctuating. */
const SLOWDOWN_RATIO = 0.7;

/**
 * Below this many units a month, percentages are noise. Three sales dropping to two is not a 33%
 * decline, and a list that cries wolf on a quiet tenant is worse than no list.
 */
const SLOWDOWN_MIN_VOLUME = 10;

/**
 * Whether the item has a deadline attached to it.
 *
 * The strip groups on this and colours on it, so it belongs here rather than as a second list of
 * kinds kept in step by hand. A shelf emptying next month runs out whether or not anyone looks;
 * stock that is merely sitting costs money at the same rate this week and next.
 */
export type TodoUrgency = 'urgent' | 'later';

export function urgencyOf(kind: TodoKind): TodoUrgency {
  return kind === 'runningOut' || kind === 'slowdown' ? 'urgent' : 'later';
}

/**
 * The priority list, most pressing first — **everything found, nothing truncated.**
 *
 * It used to cut at three and report the rest as a count, on the grounds that a list too long to
 * read at a glance had not earned the top of the screen. That was true while the card was always
 * open; the card now starts collapsed with its count in the header, so the glance costs one line
 * whatever the length and there is nothing left for a cap to protect. Grouping by
 * {@link TodoUrgency} carries what the cut was really for — keeping what needs doing this month
 * clear of what merely costs money.
 */
export function buildTodoList(
  inventory: TenantReportDto | null,
  sales: SalesReportDto | null,
): TodoItem[] {
  return [
    ...stockItems(inventory),
    ...stalled(inventory),
    ...deadStock(inventory),
    ...slowdown(sales),
  ].sort(compare);
}

/**
 * A tier, then a key to order within it — soonest to empty first among the ones running out, biggest
 * pile first among the ones nobody is buying, deepest first among the ones merely overbought.
 *
 * Stated per kind rather than sniffed out of `params`, because the two directions are not the same
 * comparison: a small `months` is urgent for `runningOut` and unremarkable for `overstocked`.
 */
function sortKey(item: TodoItem): [tier: number, within: number] {
  switch (item.kind) {
    case 'runningOut':
      return [0, item.params['months']];
    case 'slowdown':
      return [1, 0];
    case 'stalled':
      return [2, -item.params['stock']];
    case 'deadStock':
      return [3, 0];
    case 'overstocked':
      return [4, -item.params['months']];
  }
}

function compare(a: TodoItem, b: TodoItem): number {
  const [leftTier, left] = sortKey(a);
  const [rightTier, right] = sortKey(b);

  return leftTier === rightTier ? left - right : leftTier - rightTier;
}

/**
 * Both ends of the coverage table: categories emptying sooner than a restock cycle closes, and ones
 * carrying more than half a year of demand.
 *
 * Read through `computeCoverage` rather than recomputed, so a figure here can never disagree with
 * the row the reader lands on when they follow the link — the one thing that has to hold for a
 * summary to be trusted.
 */
function stockItems(inventory: TenantReportDto | null): TodoItem[] {
  if (!inventory) return [];

  return computeCoverage(inventory.categoryDistribution, inventory.recentSalesDays)
    .filter((row) => row.recentSaleCount >= MIN_RECENT_SALES && row.monthsOfCover !== null)
    .filter((row) => row.status === 'critical' || row.status === 'overstocked')
    .map((row) => ({
      kind: row.status === 'critical' ? ('runningOut' as const) : ('overstocked' as const),
      label: row.categoryName,
      params: { months: row.monthsOfCover!, stock: row.stockCount },
      target: 'stock' as const,
    }));
}

/**
 * Categories holding real stock that sold **nothing** across the whole window.
 *
 * This is dead stock by the only definition that works from a shop's first month: it needs no
 * calendar band, no six-month history and no threshold a young tenant cannot reach. It is also the
 * strongest form of the signal — not "slow", but "no demand at all measured here".
 *
 * `computeCoverage` already calls these rows `stalled` and the supply table already lists them at
 * the bottom; nothing new is computed, the priority list simply stopped ignoring them.
 *
 * The one guard is {@link STALLED_EXPECTED_SALES}, and it self-calibrates on all three things that
 * can make a zero meaningless at once: a short window, a quiet shop, and a category too small to
 * expect anything from. A shop that sold nothing at all has nothing expected of any category, so
 * the whole rule falls silent rather than declaring every shelf dead.
 */
function stalled(inventory: TenantReportDto | null): TodoItem[] {
  if (!inventory || inventory.totalProducts === 0) return [];

  const rows = computeCoverage(inventory.categoryDistribution, inventory.recentSalesDays);
  const sold = rows.reduce((total, row) => total + row.recentSaleCount, 0);

  return rows
    .filter((row) => row.status === 'stalled')
    .filter(
      (row) => (row.stockCount / inventory.totalProducts) * sold >= STALLED_EXPECTED_SALES,
    )
    .map((row) => ({
      kind: 'stalled' as const,
      label: row.categoryName,
      params: { stock: row.stockCount, days: inventory.recentSalesDays },
      target: 'stock' as const,
    }));
}

function deadStock(inventory: TenantReportDto | null): TodoItem[] {
  if (!inventory || inventory.totalProducts === 0) return [];

  // The oldest band is last by contract, and the only open-ended one.
  const oldest = inventory.stockAgeBuckets.at(-1);

  if (!oldest) return [];

  const share = oldest.productCount / inventory.totalProducts;

  return share <= DEAD_STOCK_SHARE
    ? []
    : [
        {
          kind: 'deadStock',
          label: null,
          params: { percent: Math.round(share * 100), days: oldest.fromDays },
          target: 'stock',
        },
      ];
}

function slowdown(sales: SalesReportDto | null): TodoItem[] {
  if (!sales) return [];

  // The last bucket is the *current* month and is therefore incomplete. Comparing a half-finished
  // month against three whole ones would fire this on the first of every month, so the comparison is
  // the last complete month against the three before it.
  const months = sales.monthly.slice(0, -1);

  if (months.length < 4) return [];

  const lastComplete = months.at(-1)!.saleCount;
  const priorQuarter = months.slice(-4, -1);
  const pace = priorQuarter.reduce((sum, month) => sum + month.saleCount, 0) / priorQuarter.length;

  if (pace < SLOWDOWN_MIN_VOLUME || lastComplete >= pace * SLOWDOWN_RATIO) return [];

  return [
    {
      kind: 'slowdown',
      label: null,
      params: { percent: Math.round((1 - lastComplete / pace) * 100) },
      target: 'sales',
    },
  ];
}
