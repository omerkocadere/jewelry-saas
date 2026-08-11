import type { SalesReportDto, TenantReportDto } from '@core/api/models';
import { computeCoverage } from './stock-coverage';

/** Share of active stock in the oldest band past which it stops being a tail and starts being a problem. */
const DEAD_STOCK_SHARE = 0.2;

/** A month selling below this fraction of the preceding quarter's pace is slowing, not fluctuating. */
const SLOWDOWN_RATIO = 0.7;

/**
 * Below this many units a month, percentages are noise. Three sales dropping to two is not a 33%
 * decline, and a strip that cries wolf on a quiet tenant is worse than no strip.
 */
const SLOWDOWN_MIN_VOLUME = 10;

/**
 * A fired rule and the numbers behind it — no wording, no icon, no colour. The strip turns these
 * into sentences, which keeps the thresholds testable without dragging translations in.
 */
export interface AlertFact {
  rule: 'lowStock' | 'deadStock' | 'slowdown';
  params: Record<string, number>;
}

/**
 * The dashboard's three fixed rules, in the order they are shown.
 *
 * A configurable rule engine would need a UI, a persistence story, and a way to explain why a rule
 * fired. These three are the ones a jeweler acts on; keeping them as plain arithmetic means a wrong
 * threshold is a one-line fix rather than a data migration.
 *
 * Returns an empty array when nothing is worth saying — the strip then renders nothing at all,
 * rather than a box announcing that there is no news.
 */
export function detectAlerts(
  inventory: TenantReportDto | null,
  sales: SalesReportDto | null,
): AlertFact[] {
  return [...lowStock(inventory), ...deadStock(inventory), ...slowdown(sales)];
}

/**
 * Categories that run dry before a normal restock cycle closes. Counted through the same function
 * the supply table renders from, so the strip can never claim a number the table does not show.
 */
function lowStock(inventory: TenantReportDto | null): AlertFact[] {
  if (!inventory) return [];

  const count = computeCoverage(
    inventory.categoryDistribution,
    inventory.recentSalesDays,
  ).filter((row) => row.status === 'critical').length;

  return count === 0 ? [] : [{ rule: 'lowStock', params: { count } }];
}

function deadStock(inventory: TenantReportDto | null): AlertFact[] {
  if (!inventory || inventory.totalProducts === 0) return [];

  // The oldest band is last by contract, and the only open-ended one.
  const oldest = inventory.stockAgeBuckets.at(-1);
  if (!oldest) return [];

  const share = oldest.productCount / inventory.totalProducts;

  return share <= DEAD_STOCK_SHARE
    ? []
    : [{ rule: 'deadStock', params: { percent: Math.round(share * 100), days: oldest.fromDays } }];
}

function slowdown(sales: SalesReportDto | null): AlertFact[] {
  if (!sales) return [];

  // The last bucket is the *current* month and is therefore incomplete. Comparing a half-finished
  // month against three whole ones would fire this rule on the first of every month, so the
  // comparison is the last complete month against the three before it.
  const months = sales.monthly.slice(0, -1);
  if (months.length < 4) return [];

  const lastComplete = months.at(-1)!.saleCount;
  const priorQuarter = months.slice(-4, -1);
  const pace = priorQuarter.reduce((sum, month) => sum + month.saleCount, 0) / priorQuarter.length;

  if (pace < SLOWDOWN_MIN_VOLUME || lastComplete >= pace * SLOWDOWN_RATIO) return [];

  return [{ rule: 'slowdown', params: { percent: Math.round((1 - lastComplete / pace) * 100) } }];
}
