import { DecimalPipe, formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import { injectT } from '@core/i18n';
import { GRAM_DIGITS_INFO } from '@shared/money';
import { MetricTile } from '../metric-tile/metric-tile';
import { STAT_ACCENT_CLASSES, StatAccent } from '../stat-card/stat-accent';

/**
 * `DecimalPipe` digitsInfo per kind — precision lives here so callers declare intent, not encoding.
 *
 * **`count` and `rate` differ only in precision, and the split is the point.** A tally of things is
 * whole: "1.477", never "1.477,00", which reads as a measurement of something divisible. A rate is a
 * count divided by its window and is almost never whole — at day grain a shop selling twenty pieces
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

/** Keyed by `Math.sign`. A dash for no movement: "unchanged" is a third state, and an arrow always
 *  implies movement. */
const DELTA_ICONS: Record<number, string> = {
  [-1]: 'pi-arrow-down',
  0: 'pi-minus',
  1: 'pi-arrow-up',
};

const DELTA_SIGNS: Record<number, string> = { [-1]: '-', 0: '', 1: '+' };

/**
 * How far a change has to move, in whole percent, before it is called good or bad.
 *
 * A shop's day is noisy: 9,7 gr against a usual 10 is a slow minute, not a bad day, and painting it
 * red teaches the jeweler to read past red. Inside the band the arrow and the sign still say which
 * way it went — only the verdict stays out of it, and the tile stays blue. Measured on the
 * *displayed* percentage, so "5%" is blue every time and "6%" is red or green every time, never two
 * identical labels in two colours.
 */
const FLAT_BAND_PERCENT = 5;

export type DeltaTone = 'up' | 'down' | 'flat';

/**
 * Which way a rounded percentage moved, or `flat` while it is inside the dead band — or while a
 * period still running has only fallen short so far.
 *
 * **A running period can prove it beat a normal one, never that it missed.** Sales only accumulate,
 * so a day already past a normal day's sales is a good day whatever the afternoon brings; a day at 30%
 * of a normal one at eleven in the morning is simply eleven in the morning. Painted red, "Satılan
 * (Bugün)" was red most of every trading day and the week tile on its first day — the jeweler learns
 * the hour and learns to read past red. The arrow and the figure still say where it stands.
 */
export function toneOf(shown: number, running: boolean): DeltaTone {
  if (Math.abs(shown) <= FLAT_BAND_PERCENT) return 'flat';
  if (shown > 0) return 'up';

  return running ? 'flat' : 'down';
}

/** Blue is the reading with no verdict — a tile that did not move, or has nothing to move against. */
const TONE_ACCENT: Record<DeltaTone, StatAccent> = {
  up: 'success',
  down: 'error',
  flat: 'info',
};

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
    /**
     * The figure belongs to a period that has not ended — today, this week — measured against a whole
     * normal one. Only a rise earns it a colour; see `toneOf`.
     */
    running?: boolean;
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
export function deltaBadge(
  change: number | null,
  label: string,
  { running = false }: { running?: boolean } = {},
): SummaryCardData['badge'] {
  return change === null ? undefined : { value: change, label, kind: 'delta', running };
}

/** The dashboard metric tile: a number with its icon, over {@link MetricTile}'s plain shell. */
@Component({
  selector: 'app-summary-card',
  imports: [DecimalPipe, MetricTile],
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
   * The badge's arrow, figure and verdict, all read off one rounded percentage so they cannot
   * disagree: a change of 0,3% used to print "↑ +0%", an up arrow beside a number that says nothing
   * moved.
   *
   * The figure is built here rather than with `DecimalPipe`, which cannot prefix a sign.
   *
   * **A tally never gets a verdict.** "12 new this week" reports growth, not good news, and it only
   * ever grows — so it keeps the up arrow and stays blue.
   */
  protected readonly badge = computed(() => {
    const badge = this.data().badge;
    if (!badge) return null;

    if (badge.kind !== 'delta') {
      return {
        icon: 'pi-arrow-up',
        text: formatNumber(badge.value, this.locale, VALUE_FORMATS.count),
        tone: 'flat' as DeltaTone,
        label: badge.label,
      };
    }

    const shown = Math.round(badge.value);
    const sign = Math.sign(shown);

    return {
      icon: DELTA_ICONS[sign],
      text: `${DELTA_SIGNS[sign]}${formatNumber(Math.abs(shown), this.locale, VALUE_FORMATS.count)}%`,
      tone: toneOf(shown, badge.running ?? false),
      label: badge.label,
    };
  });

  /**
   * The tile's colour: a state's own, else what its reading did, else blue. One value for the ground,
   * the icon and the badge's figure, so the three cannot disagree.
   */
  protected readonly accent = computed<StatAccent>(
    () => this.data().accent ?? TONE_ACCENT[this.badge()?.tone ?? 'flat'],
  );

  /** The badge's arrow and figure, in the tile's own colour; its caption stays in the page's. */
  protected readonly badgeTextClass = computed(() => STAT_ACCENT_CLASSES[this.accent()].text);
}
