import type { SalesReportDto, TenantReportDto } from '@core/api/models';

/** The year of sales, as far as this rule reads it. */
type SoldInYear = Pick<
  SalesReportDto,
  'totalSaleCount' | 'totalFineValueGoldGrams' | 'totalFineValueSilverGrams'
>;

/** The case, as far as this rule reads it. */
type HeldInStock = Pick<TenantReportDto, 'totalFineCostGoldGrams' | 'totalFineCostSilverGrams'>;

/** Whether a tenant's sales reports speak of each metal — what {@link metalsTraded} answers. */
export interface MetalsTraded {
  gold: boolean;
  silver: boolean;
}

/**
 * Which metals a tenant's sales reports speak of: the ones it sells.
 *
 * **Sold in the last twelve months, not merely held.** The rule used to be "sold or in stock", and a
 * gold jeweler with ninety grams of silver in a drawer and not one silver sale all year was shown a
 * silver column on every period, a silver tile and a silver button — each a row of noughts. A sales
 * report reports sales; what sits in the case is the stock report's, which has its own rule and still
 * shows that silver.
 *
 * **Until the first sale, the stock is the only evidence.** A tenant in its first week has sold nothing
 * to read its trade off, and a gold jeweler should not open on a report with no gold in it. That
 * exception ends at the first sale of anything: from then on the sales say what the tenant sells.
 *
 * One rule for both metals, and one place for it — the panel's table, its chart and the whole sales
 * analysis ask here, so no two of them can disagree about whether a tenant deals in silver.
 *
 * @param inventory Null while the inventory report is still in flight: read as holding nothing, so a
 * column arrives late rather than appearing and then being taken away.
 */
export function metalsTraded(sales: SoldInYear, inventory: HeldInStock | null): MetalsTraded {
  const unsold = sales.totalSaleCount === 0;

  return {
    gold:
      sales.totalFineValueGoldGrams > 0 || (unsold && (inventory?.totalFineCostGoldGrams ?? 0) > 0),
    silver:
      sales.totalFineValueSilverGrams > 0 ||
      (unsold && (inventory?.totalFineCostSilverGrams ?? 0) > 0),
  };
}
