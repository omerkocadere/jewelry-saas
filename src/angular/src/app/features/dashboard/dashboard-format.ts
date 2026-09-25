import { formatNumber } from '@angular/common';
import type { LookupData } from '@core/data/lookup-data';
import type { TranslateFn } from '@core/i18n';
import { formatGrams } from '@shared/money';
import type { SummaryCardData } from '@shared/ui';
import type { RankingMetric, Totals } from './sales-calendar';

/**
 * Turning the report's numbers and ids into the words this dashboard prints.
 *
 * Everything here was written out per component before, which is how one screen ends up spelling a
 * unit two ways or resolving the same missing name differently in two cards. The arithmetic lives in
 * `sales-calendar.ts` and stays free of `t` and the locale; this is the layer above it, and the only
 * one allowed to know what a reading is *called*.
 */

/** A figure and its unit, kept apart so a caller can size or drop the unit. */
export interface MetricReading {
  value: string;
  /** Empty for nothing — every metric here has a unit. */
  unit: string;
}

/**
 * One reading in the selected metric: the figure formatted for the locale, and its unit word.
 *
 * Two fields rather than one joined string because the callers need different things from it — the
 * record tiles set the unit a step down in size so "1.465,81 gr" does not drop its "gr" onto a
 * second line in a 97px tile, while the leader cards want the pair joined. Joining is one template
 * literal; splitting a joined string is not.
 *
 * The unit words come from `common.*`, the same keys the product screens and `SummaryCard` print,
 * because a second key saying "gr" in a second place is how two spellings of one unit reach one
 * screen.
 */
export function metricReading(
  t: TranslateFn,
  locale: string,
  totals: Totals,
  metric: RankingMetric,
): MetricReading {
  if (metric === 'count') {
    return { value: formatNumber(totals.count, locale, '1.0-0'), unit: t('common.pieceUnit') };
  }

  const grams = metric === 'gold' ? totals.gold : totals.silver;

  return { value: formatGrams(grams, locale), unit: t('common.gramUnit') };
}

/** {@link metricReading}, joined — "1.149,74 gr". */
export function metricText(
  t: TranslateFn,
  locale: string,
  totals: Totals,
  metric: RankingMetric,
): string {
  const reading = metricReading(t, locale, totals, metric);

  return `${reading.value} ${reading.unit}`;
}

/**
 * Which {@link SummaryCardData} precision a metric asks for.
 *
 * Named because the ternary was in three card builders and reads as a coincidence at each of them:
 * two of the three metrics are grams, and the mapping is not obvious from `metric === 'count'`.
 * A *rate* is the caller's own decision and is not covered here — see `VALUE_FORMATS`.
 */
export function valueKindOf(metric: RankingMetric): SummaryCardData['valueKind'] {
  return metric === 'count' ? 'count' : 'weight';
}

/**
 * A seller's display name, or the placeholder for one who never had one.
 *
 * The sale stamp (`Product.MarkSold`) snapshots an empty string for a user with no name on file, so the fallback is
 * not hypothetical — and it was applied in two components that each knew the key for it.
 */
export function sellerLabel(t: TranslateFn, name: string): string {
  return name.trim() || t('reports.unknownSeller');
}

/**
 * A category's name, falling back to whatever the caller can offer until the lookup has loaded.
 *
 * The fallback differs by caller and that part is real: the sales series carries the server's
 * category *code*, the pulse leader rows carry only an id. What is shared is that both must survive
 * the window before `LookupData` resolves, and neither may print "undefined".
 */
export function categoryLabel(
  lookup: LookupData,
  id: number | null | undefined,
  fallback: string,
): string {
  return (id == null ? undefined : lookup.getCategoryById(id)?.name) ?? fallback;
}
