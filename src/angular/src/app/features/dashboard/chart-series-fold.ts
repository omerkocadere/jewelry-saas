/**
 * Series kept individually on the mix chart before the rest fold into one "Diğer" line — six plus
 * "Diğer" is seven fills, under the eight-hue ceiling past which a categorical palette stops being
 * distinguishable. The ranking table has no such ceiling and shows every row unfolded; only the
 * chart needs this — it used to be the backend's job (`SalesWindow.BuildSeries`), moved here once
 * the ranking table needed the full, unfolded list.
 */
export const MAX_CHART_SERIES = 6;

/** What the mix chart needs per line — a resolved label and the three monthly arrays. */
export interface ChartSeriesRow {
  label: string;
  monthlySaleCounts: number[];
  monthlyFineValueGoldGrams: number[];
  monthlyFineValueSilverGrams: number[];
}

/** A dimension row with its display label already resolved by the caller (language, lookups). */
export interface LabeledSeriesRow extends ChartSeriesRow {
  id?: number | null;
  totalSaleCount: number;
}

/** Element-wise sum, e.g. several rows' 24-month arrays folded into the "Diğer" line's one array. */
function sumArrays(rows: number[][]): number[] {
  return rows[0].map((_, i) => rows.reduce((sum, r) => sum + r[i], 0));
}

/**
 * Ranks rows by `totalSaleCount` (the last 12 months' unit count) — independent of whichever metric
 * the caller currently has selected, so switching metrics never reshuffles which lines are
 * individually visible. Keeps the top {@link MAX_CHART_SERIES}, folding the rest into one line
 * labelled `otherLabel`. When `ordinal` (purity), the kept rows are then re-sorted by `id` ascending
 * — same as the ranking table's own karat/millesimal order — while the folded line always sorts
 * last, same as the backend used to place it.
 */
export function foldForChart(
  rows: readonly LabeledSeriesRow[],
  ordinal: boolean,
  otherLabel: string,
): ChartSeriesRow[] {
  const ranked = [...rows].sort((a, b) => b.totalSaleCount - a.totalSaleCount);
  const kept = ranked.slice(0, MAX_CHART_SERIES);
  const overflow = ranked.slice(MAX_CHART_SERIES);

  // Sorted in place: `kept` is a fresh slice of a fresh copy, so nothing the caller holds moves.
  if (ordinal) kept.sort((a, b) => (a.id ?? Infinity) - (b.id ?? Infinity));

  const result: ChartSeriesRow[] = kept;

  if (overflow.length > 0) {
    result.push({
      label: otherLabel,
      monthlySaleCounts: sumArrays(overflow.map((r) => r.monthlySaleCounts)),
      monthlyFineValueGoldGrams: sumArrays(overflow.map((r) => r.monthlyFineValueGoldGrams)),
      monthlyFineValueSilverGrams: sumArrays(overflow.map((r) => r.monthlyFineValueSilverGrams)),
    });
  }

  return result;
}
