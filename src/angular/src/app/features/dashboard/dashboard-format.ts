import { formatNumber } from '@angular/common';
import type { ValuableKind } from '@core/api/models';
import type { LookupData } from '@core/data/lookup-data';
import type { TranslateFn } from '@core/i18n';
import { formatGrams } from '@shared/money';
import type { SummaryCardData } from '@shared/ui';
import { kindLabelKey } from '@shared/valuables/valuable';
import { metalOfPurity, purityLabel } from './purity-label';
import type { RankingMetric, Totals } from './sales-calendar';
import type { ShareDimension } from './stock-shares';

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
 * second line in a 97px tile, while the period summary's comparison lines and the breakdown rows want
 * the pair joined. Joining is one template literal; splitting a joined string is not.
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
 * A fiş snapshots an empty string for a user with no name on file, so the fallback is not
 * hypothetical — and it was applied in two components that each knew the key for it.
 */
export function sellerLabel(t: TranslateFn, name: string): string {
  return name.trim() || t('reports.unknownSeller');
}

/**
 * A category's name, falling back to whatever the caller can offer until the lookup has loaded.
 *
 * The rows of both sales breakdowns carry the server's category *code*, and that is what they hand
 * in: for the moment before `LookupData` resolves a code reads as a label, where "undefined" or a
 * bare id would read as a fault.
 */
export function categoryLabel(
  lookup: LookupData,
  id: number | null | undefined,
  fallback: string,
): string {
  return (id == null ? undefined : lookup.getCategoryById(id)?.name) ?? fallback;
}

/**
 * What a valuable sold out of the drawer is called: a coin by its own name, anything weighed by its
 * kind.
 *
 * The server sends a coin's catalog *code* — "CEYREK" — for the reason it sends a category's: the
 * report is cached per tenant, not per language. A bar and hurda carry no code at all; their kind is
 * their name. So is a coin's, where the catalog did not say which coin it was.
 */
export function valuableLabel(
  t: TranslateFn,
  kind: ValuableKind,
  coinCode: string | null | undefined,
): string {
  return kind === 'GoldCoin' && coinCode ? t(`goldCoin.${coinCode}`) : t(kindLabelKey(kind));
}

/** As much of a dimension row as naming it takes — the twelve-month series and the period rows both fit. */
export interface DimensionRow {
  id?: number | null;
  /** Set on the goods rows that are not a category: a coin, gram altın, a bar. */
  valuable?: ValuableKind | null;
  label: string;
}

/**
 * What a row of one of the four dimensions is called on screen.
 *
 * The server sends only what it can without knowing the language: a store name, a seller's snapshot
 * name, a category or coin *code*, a purity number. Everything readable is resolved here — once,
 * because the twelve-month ranking and the period breakdown print the same rows and must not name
 * them two ways.
 */
export function dimensionLabel(
  t: TranslateFn,
  lookup: LookupData,
  dimension: ShareDimension,
  row: DimensionRow,
): string {
  switch (dimension) {
    case 'purity': {
      if (row.id === null || row.id === undefined) return t('reports.noPurity');

      // Only the number is on hand here, so the metal is derived from it — the inventory half of
      // the dashboard knows which list a row came from and passes it instead.
      return purityLabel(t, row.id, metalOfPurity(row.id));
    }
    case 'category':
      // What sold is a category or the valuable itself: a çeyrek is a row of its own beside the
      // necklaces, with the coin's code where a category row has the category's.
      if (row.valuable) return valuableLabel(t, row.valuable, row.label);

      // Falls back to the code the server sent when the category list has not loaded yet.
      return categoryLabel(lookup, row.id, row.label);
    case 'seller':
      return sellerLabel(t, row.label);
    default:
      return row.label;
  }
}
