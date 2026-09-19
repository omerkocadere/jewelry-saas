import type { TenantReportDto } from '@core/api/models';
import type { RankingMetric } from './sales-calendar';
import { valueOf } from './sales-calendar';

/** The dimensions a ranking row can be cut by. Sellers hold no stock, so they have no share here. */
export type ShareDimension = 'purity' | 'category' | 'store' | 'seller';

/**
 * Each dimension value's share of the stock standing in the case right now, keyed by the same id the
 * sales series uses — category id, store id, karat value.
 *
 * **Nothing is fetched for this.** Both halves of the dashboard are already on screen and the keys
 * line up exactly, so it is a join, not a request.
 *
 * Null for the seller dimension, while the inventory half is still in flight, and when the whole
 * dimension holds nothing in the selected metric: a salesperson holds no stock, and a column of
 * dashes would say less than no column at all.
 *
 * **A metal's rows are read only under its own metric.** Counting silver grams toward a gold share
 * would divide two different substances into one percentage — which is why the purity branch drops
 * the other metal's list outright rather than summing both.
 *
 * **Under a gram metric these are has-with-işçilik shares**, because that is what the inventory
 * report now reports — see `StockValuation` on the server. The sales share they are compared against
 * is the same quantity, so the two agree on what a gram means; where they differ is that this one is
 * read off the cards as they stand and that one off what each sale sealed. `stockAction`'s reason 4
 * says what that does and does not change.
 *
 * Extracted from `SalesPanel` because `stockAction` bases every verdict it prints on these numbers,
 * and a verdict engine with a spec fed by a join without one pins only half the answer.
 */
export function stockShares(
  inventory: TenantReportDto | null,
  dimension: ShareDimension,
  metric: RankingMetric,
): Map<number, number> | null {
  if (!inventory || dimension === 'seller') return null;

  const rows = shareRows(inventory, dimension, metric);
  const total = rows.reduce((sum, row) => sum + row.value, 0);

  if (total === 0) return null;

  return new Map(rows.map((row) => [row.id, (row.value / total) * 100]));
}

function shareRows(
  inventory: TenantReportDto,
  dimension: Exclude<ShareDimension, 'seller'>,
  metric: RankingMetric,
): { id: number; value: number }[] {
  if (dimension === 'category') {
    return inventory.categoryDistribution.map((c) => ({
      id: c.categoryId,
      // The distribution rows carry the same three measures under the inventory half's names, so
      // they are read through the one metric accessor rather than a ternary chain per dimension.
      value: valueOf(
        { count: c.productCount, gold: c.fineCostGoldGrams, silver: c.fineCostSilverGrams },
        metric,
      ),
    }));
  }

  if (dimension === 'store') {
    return inventory.storeDistribution.map((s) => ({
      id: s.storeId,
      value: valueOf(
        { count: s.productCount, gold: s.fineCostGoldGrams, silver: s.fineCostSilverGrams },
        metric,
      ),
    }));
  }

  // A purity row already knows which metal it belongs to — it came off that metal's list — so the
  // metric selects the list rather than a field.
  return [
    ...(metric === 'silver' ? [] : inventory.goldPurityDistribution),
    ...(metric === 'gold' ? [] : inventory.silverPurityDistribution),
  ].map((p) => ({
    id: p.purity,
    value: metric === 'count' ? p.productCount : p.fineCostGrams,
  }));
}
