import type { SalesSeriesDto, TenantReportDto } from '@core/api/models';
import type { RankingMetric, Totals } from './sales-calendar';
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

/**
 * A ranking row's sales, as the ranking reads them: shelf pieces wherever stock stands behind the
 * dimension, and every sale for a seller.
 *
 * **The sales half of the comparison {@link stockShares} is the other half of.** A row's share of
 * sales is set beside its share of the case to say whether the shop holds too much or too little of
 * it — and the case holds barcoded pieces. A hundred çeyrek sold out of the drawer are sales, and are
 * in every chart and total; counted into this comparison they would give a store, or 22 ayar, a
 * share of sales its stock could never match, and every row would read as wanting more stock.
 *
 * A seller holds no stock, so nothing is being compared and everything they sold counts.
 */
export function rankedSales(
  row: Pick<
    SalesSeriesDto,
    | 'totalSaleCount'
    | 'totalFineValueGoldGrams'
    | 'totalFineValueSilverGrams'
    | 'shelfSaleCount'
    | 'shelfFineValueGoldGrams'
    | 'shelfFineValueSilverGrams'
  >,
  dimension: ShareDimension,
): Pick<Totals, RankingMetric> {
  return dimension === 'seller'
    ? {
        count: row.totalSaleCount,
        gold: row.totalFineValueGoldGrams,
        silver: row.totalFineValueSilverGrams,
      }
    : {
        count: row.shelfSaleCount,
        gold: row.shelfFineValueGoldGrams,
        silver: row.shelfFineValueSilverGrams,
      };
}

/**
 * How many pieces a dimension sold out of the drawer — what a stock-backed ranking leaves out, and
 * so has to say it left out.
 */
export function offShelfCount(
  rows: readonly Pick<SalesSeriesDto, 'totalSaleCount' | 'shelfSaleCount'>[],
): number {
  return rows.reduce((sum, row) => sum + row.totalSaleCount - row.shelfSaleCount, 0);
}
