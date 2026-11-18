import { formatDate, formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { SalesReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { currencySymbol, formatGrams } from '@shared/money';
import { DeltaBadge, deltaReading, DeltaReading, Explain } from '@shared/ui';
import { Card } from 'primeng/card';
import { metricText } from '../dashboard-format';
import type { MetalsTraded } from '../metals-traded';
import {
  changeAgainst,
  comparedWhileRunning,
  paceTrend,
  PeriodRow,
  periodRows,
} from '../period-report';
import { RATE_DAYS } from '../pulse-metrics';
import {
  DailyPoint,
  PeriodMetric,
  PulsePeriod,
  toDate,
  toDayNumber,
  Totals,
} from '../sales-calendar';

/**
 * The explanation behind each column heading's "?".
 *
 * Revenue and has are the two a reader takes for one figure — they move together most days — so each
 * says what it is and when the two part. The piece count says how it counts: a coin by the piece,
 * weighed metal by the sale — or "2 adet" beside two çeyrek and five grams of gram altın reads as a
 * miscount.
 */
const COLUMN_HELP: Record<PeriodMetric, string> = {
  revenue: 'reports.period.help.revenue',
  gold: 'reports.period.help.fine',
  silver: 'reports.period.help.fine',
  count: 'reports.period.help.count',
};

/**
 * How wide each figure column is from `sm`, where the table is laid out fixed.
 *
 * **Set, not left to the headings.** In an auto layout a column is as wide as the widest thing in it,
 * and the widest thing in the has column was its heading — "Has altın (gr) ?" — so it came out half
 * as wide again as revenue beside it and the figures stood at uneven distances from one another. The
 * three measures that are numbers of the same size get one width; the piece count, which never needs
 * more than a few digits, a narrower one. Whole class names, for Tailwind's scanner.
 */
const COLUMN_WIDTH: Record<PeriodMetric, string> = {
  revenue: 'sm:w-32',
  gold: 'sm:w-32',
  silver: 'sm:w-32',
  count: 'sm:w-24',
};

/** One figure of the table, and how the period so far stands against it. */
interface TableCell {
  /** Already formatted; a dash where there is nothing to measure against yet. */
  text: string;
  /**
   * The period so far against this figure. Null on the period's own line, and wherever a percentage
   * would be a claim about nothing — the figure is nought, or not known yet.
   */
  delta: DeltaReading | null;
}

/** One line of the table as it is printed. */
interface TableRow {
  key: PeriodRow['key'];
  /** "Bugün", "Dün", "Geçen Pazartesi", "Normal bir gün". */
  label: string;
  /** Which days the line is — a date, a range, or how the pace was measured. */
  detail: string;
  /**
   * On the pace line alone: how the pace itself has moved against the thirty days before it, with
   * what it was measured in and against. Null on every other line, and where nothing older exists.
   */
  trend: { reading: DeltaReading; label: string } | null;
  /** One cell per column. */
  cells: TableCell[];
}

/**
 * How the selected period is going, as a table: the period so far on the first line, and under it
 * the stretches it is naturally set beside — one measure a column, so every comparison is two
 * figures in the same unit, one above the other.
 *
 * **This replaces a headline with three percentages around it.** That card said "-%90 against your
 * normal pace" without printing the pace, "-%57" on a tile below it against a different thirty days,
 * and two more changes against yesterday and last week. Four baselines, one of them visible. The
 * owner's verdict — "çok fazla sayı var ve sayılar birbirini tutmuyor" — was accurate: the
 * figures did agree, and nothing on the screen let a reader check that they did.
 *
 * **So every percentage sits under the figure it was measured against, and every line says what it
 * is.** Each line carries its own dates, the pace line says how it was measured, and the change beneath
 * a figure is the period so far against *that* figure — its other half is one line up, not somewhere
 * else on the page. A stretch that sold nothing is printed as noughts, never dropped: an empty Tuesday
 * is the answer to "geçen Salı nasıldı", and it carries no percentage, since a rise from nought is not
 * one. The one percentage that is about a line rather than the period — how the normal pace itself
 * has moved — is printed on that line, under its name.
 *
 * **Whether a shortfall is a verdict follows `DASHBOARD-THRESHOLDS.md` #15**, a line at a time: see
 * `comparedWhileRunning`. Read live, nothing here is ever red — eleven in the morning is not a bad
 * day. Read as of a day that has ended, behind is behind.
 *
 * **Units ride the column headings**, not the cells, so four figures fit a phone's width without
 * abbreviating a single one of them. And on a phone a line's name sits above its figures rather than
 * beside them — the template says how, and why it is still a `<table>`.
 *
 * Arithmetic on data already in hand, like the rest of the report — switching period issues no
 * request.
 */
@Component({
  selector: 'app-period-table',
  host: { class: 'block' },
  imports: [Card, DeltaBadge, Explain],
  templateUrl: './period-table.html',
})
export class PeriodTable {
  readonly sales = input.required<SalesReportDto>();

  /** The daily series the report already derived — one derivation for every block that reads it. */
  readonly soldPoints = input.required<readonly DailyPoint[]>();

  readonly period = input.required<PulsePeriod>();

  /** Whether the tenant deals in each metal — a column of noughts is dropped rather than drawn. */
  readonly metals = input.required<MetalsTraded>();

  /**
   * The report is read as it stands now, not as of a day that has ended — which decides what the
   * lines are called ("Dün" against "Bir önceki gün") and whether trailing one is a verdict.
   */
  readonly live = input.required<boolean>();

  /** What the period is called on this page — "Bugün", or the day's own date. */
  readonly periodLabel = input.required<string>();

  /**
   * What came into the case over the period, or null while the inventory half is still loading: a
   * line reading "0 adet" that becomes "18" a second later is worse than one that arrives late.
   */
  readonly intake = input.required<Totals | null>();

  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /** Revenue and the piece count always; a has column for each metal the tenant sells. */
  private readonly metrics = computed<PeriodMetric[]>(() => [
    'revenue',
    ...(this.metals().gold ? (['gold'] as const) : []),
    ...(this.metals().silver ? (['silver'] as const) : []),
    'count',
  ]);

  protected readonly columns = computed(() =>
    this.metrics().map((metric) => ({
      metric,
      label: this.t(`reports.period.column.${metric}`, {
        // Only the revenue heading reads it: "Ciro (₺)".
        currency: currencySymbol(this.sales().currency),
      }),
      help: COLUMN_HELP[metric],
      width: COLUMN_WIDTH[metric],
    })),
  );

  /**
   * The measure the pace's own trend is quoted in: the metal the tenant sells, as a jeweler counts —
   * and what the pieces sold for where it sells neither.
   */
  private readonly trendMetric = computed<PeriodMetric>(() => {
    const { gold, silver } = this.metals();

    if (gold) return 'gold';

    return silver ? 'silver' : 'revenue';
  });

  /** The table's lines and the days each reads — what its figures, and the note under them, cover. */
  private readonly lines = computed(() =>
    periodRows(this.soldPoints(), this.period(), this.sales().periodStarts),
  );

  protected readonly rows = computed<TableRow[]>(() => {
    const period = this.period();
    const metrics = this.metrics();
    const points = this.soldPoints();
    const lines = this.lines();
    const current = lines[0];
    const elapsed = current.range.to - current.range.from + 1;

    return lines.map((line) => ({
      key: line.key,
      label: this.label(line, period),
      detail: this.detail(line, period, elapsed),
      trend: line.key === 'normal' ? this.trend(points, line) : null,
      cells: metrics.map((metric) => ({
        text: this.figure(line, metric),
        delta: this.delta(current, line, metric),
      })),
    }));
  });

  /**
   * What the percentages are, in one sentence — then the first of them worked through on the
   * tenant's own figures.
   *
   * **The rule alone did not land.** "Percentages: how far today is ahead of or behind the figure
   * above" was read by the owner and meant nothing to him; the same sentence with "Bu ay 22.310 ₺,
   * Geçen ay 700.005 ₺ → -97%" under it is the thing he can check against the table above. The
   * example is the first line whose revenue differs from the period's — an equal pair is no example.
   */
  protected readonly deltaNote = computed(() => {
    const period = this.periodLabel();
    const rule = this.t('reports.period.deltaNote', { period });
    const [current, ...others] = this.rows();
    // The revenue column is always the first: `metrics` opens with it.
    const line = others.find(
      (row) => row.cells[0].delta && row.cells[0].text !== current.cells[0].text,
    );
    const delta = line?.cells[0].delta;

    if (line === undefined || delta === null || delta === undefined) return rule;

    const symbol = currencySymbol(this.sales().currency);
    const example = this.t('reports.period.deltaExample', {
      period,
      now: `${current.cells[0].text} ${symbol}`,
      line: line.label,
      other: `${line.cells[0].text} ${symbol}`,
      change: delta.text,
    });

    return `${rule} ${example}`;
  });

  /**
   * "3 adet · 12,40 gr has altın" — what the tenant took in over the period, in the units its columns
   * are in. Null while the inventory half has not arrived.
   */
  protected readonly intakeLine = computed(() => {
    const intake = this.intake();

    if (intake === null) return null;

    const weight = (metal: 'gold' | 'silver') =>
      this.t(`reports.period.intake.${metal}`, {
        value: metricText(this.t, this.locale, intake, metal),
      });

    return {
      label: this.t('reports.period.intake.label', { period: this.periodLabel() }),
      value: [
        metricText(this.t, this.locale, intake, 'count'),
        ...(this.metals().gold ? [weight('gold')] : []),
        ...(this.metals().silver ? [weight('silver')] : []),
      ].join(' · '),
    };
  });

  /**
   * Sales the revenue column cannot include, formatted here because Transloco interpolates raw
   * values. Nought in a tenant that never changed its currency, which is nearly every tenant.
   *
   * Counted over the days the lines read and no others: a currency change months ago leaves every
   * figure on a day, week or month table complete, and a note under it would say otherwise.
   */
  protected readonly otherCurrencyNote = computed(() => {
    const ranges = this.lines().map((line) => line.range);
    const count = this.sales().daily.reduce((sum, day) => {
      const n = toDayNumber(day.date);

      return ranges.some((range) => n >= range.from && n <= range.to)
        ? sum + day.otherCurrencySaleCount
        : sum;
    }, 0);

    return count > 0
      ? this.t('reports.period.otherCurrency', {
          count: formatNumber(count, this.locale, '1.0-0'),
          currency: currencySymbol(this.sales().currency),
        })
      : null;
  });

  /**
   * Which of the two sets of names the lines take: "Dün" and "Geçen Pazartesi" for a day read live,
   * "Bir önceki gün" and "Önceki Pazartesi" for one read after it has ended — where "yesterday"
   * would name the wrong day.
   */
  private readonly names = computed(() => (this.live() ? 'row' : 'rowPast'));

  private label(line: PeriodRow, period: PulsePeriod): string {
    switch (line.key) {
      case 'current':
        return this.live()
          ? this.t(`reports.pulse.${period}`)
          : this.t(`reports.period.rowPast.current.${period}`);
      case 'normal':
        return this.t(`reports.period.row.normal.${period === 'day' ? 'day' : 'span'}`);
      default:
        return this.t(`reports.period.${this.names()}.${line.key}`, {
          // Only `sameWeekday` reads it. The line's own day, so the name is the one a reader would
          // say — "Geçen Perşembe" — rather than a date to work out.
          weekday: formatDate(toDate(line.range.from), 'EEEE', this.locale, 'UTC'),
        });
    }
  }

  /**
   * The line's days, or — for the pace — how it was reached.
   *
   * UTC throughout: the day numbers are UTC calendar days, and letting the browser's zone apply
   * would print the day before west of Greenwich.
   */
  private detail(line: PeriodRow, period: PulsePeriod, elapsed: number): string {
    if (line.key === 'normal') {
      if (line.totals === null) {
        return this.t('reports.period.row.normalPending', { days: RATE_DAYS });
      }

      return this.t(
        `reports.period.${this.names()}.normalBasis.${period === 'day' ? 'day' : 'span'}`,
        { days: RATE_DAYS, elapsed },
      );
    }

    const { from, to } = line.range;
    const day = (value: number, format: string) =>
      formatDate(toDate(value), format, this.locale, 'UTC');

    if (from !== to) return `${day(from, 'd MMM')} – ${day(to, 'd MMM')}`;

    // One day names its weekday — except the line whose own name already does: "Geçen Pazartesi ·
    // 28 Eylül Pazartesi" says it twice.
    return day(from, line.key === 'sameWeekday' ? 'd MMMM' : 'd MMMM EEEE');
  }

  /**
   * How the pace on this line has itself moved. Over two windows that have both ended, so it is
   * never `running`: a pace that fell is a pace that fell.
   */
  private trend(points: readonly DailyPoint[], normal: PeriodRow): TableRow['trend'] {
    const metric = this.trendMetric();
    const change = paceTrend(points, normal, metric);

    return change === null
      ? null
      : {
          reading: deltaReading(change, false, this.locale),
          label: this.t('reports.period.row.normalTrend', {
            metric: this.t(`reports.metric.${metric}`),
            days: RATE_DAYS,
          }),
        };
  }

  private delta(current: PeriodRow, line: PeriodRow, metric: PeriodMetric): DeltaReading | null {
    // The first line is the period itself, and is never null — only the pace line can be.
    const change = changeAgainst(current.totals!, line, metric);

    return change === null
      ? null
      : deltaReading(change, comparedWhileRunning(current, line, this.live()), this.locale);
  }

  private figure(line: PeriodRow, metric: PeriodMetric): string {
    if (line.totals === null) return '—';

    const value = line.totals[metric];

    if (metric === 'revenue') return formatNumber(value, this.locale, '1.2-2');
    if (metric !== 'count') return formatGrams(value, this.locale);

    // A pace is an average, and an average of pieces is almost never whole: printed as a whole
    // number, 0,7 pieces a day read as a flat "1".
    return formatNumber(value, this.locale, line.key === 'normal' ? '1.0-1' : '1.0-0');
  }
}
