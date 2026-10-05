import { formatDate } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, LOCALE_ID } from '@angular/core';
import type { SalesReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ChartCard, MultiSeriesConfig } from '@shared/ui';
import { monthPairs, weekPair } from '../period-report';
import {
  DailyPoint,
  measuresOf,
  PeriodMetric,
  PulsePeriod,
  toDate,
  toDayNumber,
  Totals,
  valueOf,
  weeklyBuckets,
} from '../sales-calendar';
import { SelectorField } from '../selector-field';
import { labelledOptions } from '../selectors';

/** Weeks the week chart draws — two months of them, the running one last. */
const SUMMARY_WEEKS = 8;

/** Months the month chart draws, each beside the same month a year earlier. */
const SUMMARY_MONTHS = 6;

/**
 * The selected period among its neighbours, as columns: the days of this week, the last weeks, the
 * last months.
 *
 * The table above it gives the period three figures to stand beside; this gives it the rest of the
 * row. One picture answers "how is today going against the other days of this week" (the bars beside
 * it) and "against the same day last week" (the bar behind it).
 *
 * **Its own measure selector, on the card it drives.** The table prints every measure at once, so
 * nothing page-wide needs choosing; a chart can draw only one. Has leads where the shop holds a
 * metal, because a column of liras across months is a column of different liras — the reason the
 * whole analysis section counts in has — and revenue is one tap away for the reader comparing days.
 *
 * **Days and months carry a benchmark behind them; weeks do not.** A day belongs beside the same
 * weekday last week and a month beside the same month last year — the same trading conditions a
 * cycle earlier. Week 33 of last year is not the same trading week as week 33 of this one, which is
 * why the twelve-month trend draws its weekly view bare as well.
 *
 * No values printed on the bars: the table states the figures that matter, and fourteen labels over
 * fourteen narrow columns state none of them legibly. A tap on a bar reports its own.
 */
@Component({
  selector: 'app-period-chart',
  host: { class: 'block' },
  imports: [ChartCard, SelectorField],
  templateUrl: './period-chart.html',
})
export class PeriodChart {
  readonly sales = input.required<SalesReportDto>();

  /** The daily series the report already derived — see `PeriodPanel.soldPoints`. */
  readonly soldPoints = input.required<readonly DailyPoint[]>();

  readonly period = input.required<PulsePeriod>();

  /** Whether the shop deals in each metal — a measure it holds nothing under is not offered. */
  readonly hasGold = input.required<boolean>();
  readonly hasSilver = input.required<boolean>();

  /** The report is read as it stands now — which is when its last bucket is "Bugün" rather than a date. */
  readonly live = input.required<boolean>();

  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /**
   * `linkedSignal`, so a choice survives a change in what the shop holds and falls back where it
   * cannot — the store filter can narrow a gold-and-silver shop to a branch that sells one of them.
   */
  protected readonly metric = linkedSignal<{ gold: boolean; silver: boolean }, PeriodMetric>({
    source: () => ({ gold: this.hasGold(), silver: this.hasSilver() }),
    computation: ({ gold, silver }, previous) => {
      const held = gold ? 'gold' : silver ? 'silver' : 'revenue';
      const chosen = previous?.value;

      if (chosen === undefined) return held;
      if ((chosen === 'gold' && !gold) || (chosen === 'silver' && !silver)) return held;

      return chosen;
    },
  });

  /** The table's own column order, so the selector and the columns above it read the same way. */
  protected readonly metricOptions = computed(() =>
    labelledOptions(
      this.t,
      (['revenue', 'gold', 'silver', 'count'] as const).filter(
        (value) => (value !== 'gold' || this.hasGold()) && (value !== 'silver' || this.hasSilver()),
      ),
      'reports.metric',
    ),
  );

  protected readonly chartConfig = computed<MultiSeriesConfig>(() => {
    const metric = this.metric();
    const period = this.period();
    const today = toDayNumber(this.sales().periodStarts.day);
    // Read live, the running bucket is named for what it is — "Bugün" — so the bar the first line of
    // the table describes can be found without counting. Read as of a day that has ended, the day is
    // one of its own week's, and takes the label its neighbours take.
    const running = this.live() ? this.t(`reports.pulse.${period}`) : null;
    const values = (buckets: readonly Totals[]) => buckets.map((bucket) => valueOf(bucket, metric));

    // "Bu haftanın günleri" is true of a day read live and false of one last month: read as of a day
    // that has ended, the chart and its series are named for that day's week, not this one.
    const names = this.live() ? 'chart' : 'chartPast';

    const base = {
      title: this.t(`reports.period.${names}.title.${period}`, {
        weeks: SUMMARY_WEEKS,
        months: SUMMARY_MONTHS,
      }),
      type: 'bar' as const,
      compact: true,
      labelSeries: [],
    };

    if (period === 'day') {
      const pair = weekPair(this.soldPoints(), today);

      return {
        ...base,
        categories: pair.days.map((day) =>
          day === today && running !== null
            ? running
            : formatDate(toDate(day), 'EEE', this.locale, 'UTC'),
        ),
        series: this.withBenchmark(
          { name: this.t(`reports.period.${names}.lastWeek`), data: values(pair.previous) },
          { name: this.t(`reports.period.${names}.thisWeek`), data: values(pair.current) },
        ),
      };
    }

    if (period === 'week') {
      const weeks = weeklyBuckets(this.soldPoints(), today, SUMMARY_WEEKS);

      return {
        ...base,
        categories: weeks.map((week, index) =>
          index === weeks.length - 1 && running !== null
            ? running
            : formatDate(toDate(week.start), 'd MMM', this.locale, 'UTC'),
        ),
        series: [{ name: this.t(`reports.metric.${metric}`), data: values(weeks) }],
      };
    }

    const pair = monthPairs(this.sales().monthly, SUMMARY_MONTHS);

    return {
      ...base,
      categories: pair.current.map((month, index) =>
        index === pair.current.length - 1 && running !== null
          ? running
          : // UTC, because the buckets are UTC calendar months — see `SalesPanel.monthLabels`.
            formatDate(Date.UTC(month.year, month.month - 1, 1), 'MMM', this.locale, 'UTC'),
      ),
      series: this.withBenchmark(
        {
          name: this.t('reports.period.chart.yearBefore'),
          data: values(pair.yearBefore.map(measuresOf)),
        },
        {
          name: this.t(`reports.period.${names}.recentMonths`, { months: SUMMARY_MONTHS }),
          data: values(pair.current.map(measuresOf)),
        },
      ),
    };
  });

  /**
   * The subject with its benchmark behind it — or alone, where the benchmark is all zeros.
   *
   * A shop in its first week has no last week, and a grouped bar chart reserves half of every
   * column for a series that draws nothing: seven thin bars each hugging one side of its slot, under
   * a legend naming something that is not there.
   */
  private withBenchmark(
    benchmark: { name: string; data: number[] },
    subject: { name: string; data: number[] },
  ): MultiSeriesConfig['series'] {
    return benchmark.data.some((value) => value > 0)
      ? [{ ...benchmark, comparison: true }, subject]
      : [subject];
  }
}
