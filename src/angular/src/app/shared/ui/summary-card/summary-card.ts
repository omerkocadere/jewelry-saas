import { DecimalPipe, formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import { injectT } from '@core/i18n';
import { GRAM_DIGITS_INFO } from '@shared/money';
import { deltaReading, DeltaReading, toneAccent } from '../delta-badge/delta';
import { DeltaBadge } from '../delta-badge/delta-badge';
import { MetricTile } from '../metric-tile/metric-tile';
import { StatAccent } from '../stat-card/stat-accent';

/**
 * `DecimalPipe` digitsInfo per kind — precision lives here so callers declare intent, not encoding.
 *
 * **`count` and `rate` differ only in precision, and the split is the point.** A tally of things is
 * whole: "1.477", never "1.477,00", which reads as a measurement of something divisible. A rate is a
 * count divided by its window and is almost never whole — at day grain a tenant selling twenty pieces
 * a month sells 0.67 a day, which `1.0-0` printed as a flat "1", a 49% overstatement written as an
 * exact figure. Two decimals rather than one so a fractional figure is spelled the way every gram on
 * the page is (`1.2-2`); one screen, one precision, whatever the unit.
 *
 * Widening `count` itself was tried first and reached too far: `SalesPanel`'s "Ortalama satış süresi"
 * tile takes the default kind and carries an unrounded server quotient, so it went from "23" to
 * "23,47" beside a ranking-table column printing the same quantity at `1.0-0`. A kind the two rate
 * tiles opt into leaves every other count exactly as it was.
 */
const VALUE_FORMATS = { count: '1.0-0', rate: '1.0-2', weight: GRAM_DIGITS_INFO } as const;

export interface SummaryCardData {
  title: string;
  value: number;
  /**
   * What `value` measures. Drives display precision and the printed unit; defaults to a
   * whole-number count. Pick `rate` over `count` for anything divided by a window — see
   * {@link VALUE_FORMATS}.
   */
  valueKind?: keyof typeof VALUE_FORMATS;
  subtitle?: string;
  badge?: {
    value: number;
    label: string;
    /**
     * `'delta'` reads {@link value} as a signed percentage change and picks the arrow from its sign
     * — up, down, or a dash for no movement. The default `'count'` is a plain tally ("12 new this
     * week"), which is always an increase and always points up.
     */
    kind?: 'count' | 'delta';
  };
  icon: string;
  /**
   * Set only where the tile stands for a state rather than a reading — a suspended subscription —
   * and so has a colour of its own. A reading takes its colour from its change badge, or blue.
   */
  accent?: StatAccent;
}

/**
 * A percentage-change badge, or `undefined` where there is no baseline to measure against — a jump
 * from zero is not "+100%", it is a first day.
 *
 * Beside the type it fills rather than in either caller: three card builders across two dashboard
 * components were each spelling out `{ value, label, kind: 'delta' }`, so the `kind` contract was
 * written three times and could drift from the component that reads it. Typed as the field, not as a
 * partial to spread — the spread form (`Pick<SummaryCardData, 'badge'> | object`) checked nothing on
 * its empty branch, so a misspelled key compiled into a card silently missing its badge.
 */
export function deltaBadge(change: number | null, label: string): SummaryCardData['badge'] {
  return change === null ? undefined : { value: change, label, kind: 'delta' };
}

/** The dashboard metric tile: a number with its icon, over {@link MetricTile}'s plain shell. */
@Component({
  selector: 'app-summary-card',
  imports: [DecimalPipe, DeltaBadge, MetricTile],
  templateUrl: './summary-card.html',
})
export class SummaryCard {
  readonly data = input.required<SummaryCardData>();

  private readonly locale = inject(LOCALE_ID);
  private readonly t = injectT();

  protected readonly valueFormat = computed(() => VALUE_FORMATS[this.data().valueKind ?? 'count']);

  /**
   * The unit printed after the figure, empty for a plain count.
   *
   * Decided here rather than passed in, because {@link SummaryCardData.valueKind} already names it:
   * `weight` means grams app-wide, and a caller free to label grams "adet" is a caller free to be
   * wrong. A count or a rate keeps no suffix — the card's own title says what is being counted and
   * over what, and "151 adet satılan" reads as a stutter where "1.149,74 gr" reads as a measurement.
   */
  protected readonly unit = computed(() =>
    this.data().valueKind === 'weight' ? this.t('common.gramUnit') : '',
  );

  /**
   * The badge as it is drawn — see {@link deltaReading} for how a change becomes an arrow, a figure
   * and a verdict.
   *
   * **A tally never gets a verdict.** "12 new this week" reports growth, not good news, and it only
   * ever grows — so it keeps the up arrow and stays blue.
   */
  protected readonly badge = computed<(DeltaReading & { label: string }) | null>(() => {
    const badge = this.data().badge;
    if (!badge) return null;

    if (badge.kind !== 'delta') {
      return {
        icon: 'pi-arrow-up',
        text: formatNumber(badge.value, this.locale, VALUE_FORMATS.count),
        tone: 'flat',
        label: badge.label,
      };
    }

    return {
      // Never `running`: every badge a tile draws is over days that have ended — the rate tiles,
      // the year against the year before.
      ...deltaReading(badge.value, false, this.locale),
      label: badge.label,
    };
  });

  /**
   * The tile's colour: a state's own, else what its reading did, else blue. One value for the ground,
   * the icon and the badge's figure, so the three cannot disagree.
   */
  protected readonly accent = computed<StatAccent>(
    () => this.data().accent ?? toneAccent(this.badge()?.tone ?? 'flat'),
  );
}
