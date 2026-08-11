import type { CategoryDistributionDto } from '@core/api/models';

/** Days per month, for turning the server's sales window into the rate's denominator. */
const DAYS_PER_MONTH = 30;

/** Below this a category runs dry before a normal restock cycle closes. */
export const CRITICAL_MONTHS = 1.5;

/** Above this the case is carrying more than half a year of demand at the current rate. */
export const OVERSTOCKED_MONTHS = 6;

/**
 * `stalled` is not "very overstocked" — it is a different fact. Nothing sold in the whole window,
 * so there is no rate to divide by and no honest number of months to print.
 */
export type CoverageStatus = 'critical' | 'healthy' | 'overstocked' | 'stalled';

export interface CoverageRow {
  categoryId: number;
  /** Server-supplied category name, as it arrives on the report. */
  categoryName: string;
  stockCount: number;
  recentSaleCount: number;
  /** Units sold per month across the rate window. */
  monthlyRate: number;
  /** Months of stock left at {@link monthlyRate}. Null when nothing sold — undefined, not infinite. */
  monthsOfCover: number | null;
  status: CoverageStatus;
}

/**
 * How long each category's shelf lasts at the rate it has been selling.
 *
 * Both numbers come off the same record on purpose. Deriving the sales half from the sales report
 * would look equivalent and be wrong: that response has no stock count at all (a category's shelf
 * count lives only on the inventory report) and ranks its 12-month window differently from the
 * 90-day rate below — mixing the two windows would silently misstate the rate.
 *
 * Ordered by how soon the shelf empties, so the categories to reorder are at the top and the ones
 * that never move sink to the bottom — one ordering that reads correctly in both directions.
 *
 * @param recentSalesDays The window `recentSaleCount` was counted over, straight off the report —
 * `TenantReportDto.recentSalesDays`. Taken as an argument rather than mirrored as a constant here:
 * the two would drift with nothing to fail, and every figure below would quietly be wrong.
 */
export function computeCoverage(
  categories: readonly CategoryDistributionDto[],
  recentSalesDays: number,
): CoverageRow[] {
  const windowMonths = recentSalesDays / DAYS_PER_MONTH;

  return categories
    .map((category): CoverageRow => {
      const monthlyRate = category.recentSaleCount / windowMonths;
      const monthsOfCover = monthlyRate === 0 ? null : category.productCount / monthlyRate;

      return {
        categoryId: category.categoryId,
        categoryName: category.categoryName,
        stockCount: category.productCount,
        recentSaleCount: category.recentSaleCount,
        monthlyRate,
        monthsOfCover,
        status: statusOf(monthsOfCover),
      };
    })
    .sort((a, b) => (a.monthsOfCover ?? Infinity) - (b.monthsOfCover ?? Infinity));
}

function statusOf(monthsOfCover: number | null): CoverageStatus {
  if (monthsOfCover === null) return 'stalled';
  if (monthsOfCover < CRITICAL_MONTHS) return 'critical';

  return monthsOfCover > OVERSTOCKED_MONTHS ? 'overstocked' : 'healthy';
}
