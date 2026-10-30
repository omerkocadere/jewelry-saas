import { formatDate, formatNumber } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, LOCALE_ID, signal } from '@angular/core';
import type {
  SalesMonthDto,
  SalesRecordDto,
  SalesRecordsDto,
  SalesReportDto,
  SalesSeriesDto,
  TenantReportDto,
} from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import {
  CardGrid,
  ChartCard,
  deltaBadge,
  HeatmapConfig,
  MultiSeriesConfig,
  SummaryCard,
  SummaryCardData,
} from '@shared/ui';
import { MessageModule } from 'primeng/message';
import { ChartSeriesRow, foldForChart } from '../chart-series-fold';
import { dimensionLabel, MetricReading, metricReading, valueKindOf } from '../dashboard-format';
import { metalsTraded } from '../metals-traded';
import { RankingRow, RankingTable } from '../ranking-table/ranking-table';
import { RateStrip } from '../rate-strip/rate-strip';
import {
  addTotals,
  calendarGrid,
  dominantOffsetMinutes,
  intakePoints,
  localHours,
  measuresOf,
  percentChange,
  RankingMetric,
  salesPoints,
  shelfPoints,
  startOfMonth,
  sumRange,
  sumTotals,
  toDate,
  toDayNumber,
  Totals,
  weekdayBuckets,
  weeklyBuckets,
  yearEarlier,
} from '../sales-calendar';
import { SelectorField } from '../selector-field';
import { labelledOptions } from '@shared/utils/labelled-options';
import { MIN_SALES } from '../stock-action';
import { offShelfCount, rankedSales, ShareDimension, stockShares } from '../stock-shares';

/**
 * What the month × dimension chart splits each column by — the same four the stock-share join is
 * cut by, so they are one type rather than two unions that must agree.
 */
type SalesDimension = ShareDimension;

/**
 * What the charts measure. Money is deliberately absent — see the dashboard plan. The same three
 * the ranking table beneath them switches between, so they are one type: the panel hands its
 * selection straight to that table.
 */
type SalesMetric = RankingMetric;

/** The grain of the trend chart. Days are the calendar's job — see {@link SalesPanel.calendarConfig}. */
type TrendGrain = 'week' | 'month';

/** Which axis the rhythm chart lays the tenant's trading pattern out along. */
type RhythmAxis = 'hour' | 'weekday';

/**
 * Months in the plotted window, and the divisor behind every "per month" figure on this page. The
 * response carries twice this many: the newer half is drawn, the older half is what it compares to.
 */
const MONTHS_PLOTTED = 12;

/** Weeks plotted by the weekly trend and the stock-flow chart — half a year, at one column a week. */
const TREND_WEEKS = 26;

/** Days the calendar covers. A whole number of weeks, so the grid has no ragged first column. */
const CALENDAR_DAYS = 364;

/** A Monday, for naming weekdays out of the active locale instead of seven more translation keys. */
const REFERENCE_MONDAY = toDayNumber('2026-08-10');

const MONTH_VALUE: Record<SalesMetric, (m: SalesMonthDto) => number> = {
  count: (m) => m.saleCount,
  gold: (m) => m.fineValueGoldGrams,
  silver: (m) => m.fineValueSilverGrams,
};

const DIMENSION_SERIES: Record<SalesDimension, (r: SalesReportDto) => SalesSeriesDto[]> = {
  purity: (r) => r.byPurity,
  category: (r) => r.byCategory,
  store: (r) => r.byStore,
  seller: (r) => r.bySeller,
};

const CHART_SERIES_MONTHS: Record<SalesMetric, (r: ChartSeriesRow) => number[]> = {
  count: (r) => r.monthlySaleCounts,
  gold: (r) => r.monthlyFineValueGoldGrams,
  silver: (r) => r.monthlyFineValueSilverGrams,
};

/** Which of the three record sets the calendar's tiles read — see {@link SalesPanel.records}. */
const RECORD_SET: Record<SalesMetric, keyof SalesRecordsDto> = {
  count: 'byCount',
  gold: 'byGold',
  silver: 'bySilver',
};

/**
 * The metric a jeweler holding these metals should be shown: has gold, then has silver, then the
 * piece count.
 *
 * **Has gold leads, not unit count.** A jeweler prices, buys and thinks in has — the gram of pure
 * metal a piece contains — and a count treats a 2 g ring and a 40 g bangle as one sale each. The
 * fallback is data-driven rather than a fixed default because a tenant with no gold on the books
 * (all silver, or all fixed-price stock) would otherwise open on a screen of zeros with no hint
 * that another unit would show something.
 */
function firstMetricHeld(gold: boolean, silver: boolean): SalesMetric {
  if (gold) return 'gold';
  if (silver) return 'silver';

  return 'count';
}

/**
 * The sales analysis: how fast the tenant is selling, how the year went, and what it was made of.
 *
 * The long view, on a screen of its own (`SalesAnalysis`). How today, this week and this month are
 * going is the owner's panel — a different question, read at a different moment, and the two shared
 * a page until a reader could no longer tell which "Satılan has altın" was which.
 *
 * **Everything here is arithmetic on data already in hand.** The report carries all three metrics,
 * all four dimensions, the daily grain and the hourly rhythm in one response, so every selector on
 * the page is pure client state — switching any of them issues no request. Only the store filter,
 * which lives on the parent, refetches.
 *
 * **Windows.** The response holds 24 months, 400 days and 90 days of hour-of-day. The newer 12
 * months are plotted and every monthly headline covers them; the older 12 exist to compare against.
 * Jewelry is seasonal — wedding season, Ramadan, New Year — so month-over-month reads as noise. The
 * badges therefore compare the plotted year against the year before it, measured to the same day:
 * eleven complete months against their twins, the month still running against the same days of its
 * twin, and every season counted once on both sides (see {@link SalesPanel.yearBefore}).
 */
@Component({
  selector: 'app-sales-panel',
  imports: [
    MessageModule,
    SelectorField,
    SummaryCard,
    ChartCard,
    RateStrip,
    RankingTable,
    CardGrid,
  ],
  templateUrl: './sales-panel.html',
})
export class SalesPanel {
  readonly sales = input.required<SalesReportDto>();

  /** The inventory half — stock shares, the intake series, and what a tenant yet to sell anything holds. */
  readonly inventory = input.required<TenantReportDto | null>();

  /** True when the parent narrowed to one store, which empties `byStore`. */
  readonly storeFiltered = input.required<boolean>();

  private readonly lookup = inject(LookupData);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  // ============================================================
  // Selectors
  // ============================================================

  /**
   * `linkedSignal`, not `signal`: picking a single store empties `byStore`, and a dimension left
   * pointing at it would render an empty chart with no way back to a populated one.
   */
  readonly dimension = linkedSignal<boolean, SalesDimension>({
    source: () => this.storeFiltered(),
    computation: (filtered, previous) =>
      filtered && previous?.value === 'store' ? 'category' : (previous?.value ?? 'category'),
  });

  /**
   * `linkedSignal` for the same reason {@link dimension} is: the selection has to survive a change
   * in what the tenant actually holds, and fall back where it cannot. {@link firstMetricHeld} owns
   * which unit that fallback lands on and why.
   */
  readonly metric = linkedSignal<{ gold: boolean; silver: boolean }, SalesMetric>({
    source: () => ({ gold: this.hasGold(), silver: this.hasSilver() }),
    computation: ({ gold, silver }, previous) => {
      const chosen = previous?.value;

      // A metric the tenant turns out to hold nothing under falls back the same way a first visit
      // picks: has gold, then silver, then the piece count.
      if (chosen === 'gold' && !gold) return firstMetricHeld(false, silver);
      if (chosen === 'silver' && !silver) return firstMetricHeld(gold, false);

      return chosen ?? firstMetricHeld(gold, silver);
    },
  });

  /** Months carry the year-over-year pair; weeks are the operational grain above it. */
  readonly grain = signal<TrendGrain>('month');

  readonly rhythmAxis = signal<RhythmAxis>('hour');

  /**
   * A metal the tenant does not sell gets no tile, no column and no button, rather than a row of
   * noughts — see {@link metalsTraded}, which the owner's panel asks too.
   */
  private readonly metals = computed(() => metalsTraded(this.sales(), this.inventory()));

  protected readonly hasSilver = computed(() => this.metals().silver);
  protected readonly hasGold = computed(() => this.metals().gold);

  /**
   * How many sales in the displayed year nothing sealed a has for, so they are in none of the figures
   * above — formatted here because Transloco interpolates raw values.
   *
   * Every sale seals the piece's has when it goes out — on the product row whichever door it
   * leaves by, and on the fiş for sales made before that column existed. What is left here is a sale
   * older than either, or one whose card nobody finished: no ayar, gram or işçilik, and so nothing to
   * compute. Stated rather than summed as nought — the same shape the stock cards use.
   */
  protected readonly unvaluedSalesLabel = computed(() =>
    formatNumber(this.sales().unvaluedSaleCount, this.locale, '1.0-0'),
  );

  protected readonly dimensionOptions = computed(() =>
    labelledOptions(
      this.t,
      (['category', 'purity', 'store', 'seller'] as const).filter(
        (value) => value !== 'store' || !this.storeFiltered(),
      ),
      'reports.dimension',
    ),
  );

  protected readonly metricOptions = computed(() =>
    labelledOptions(
      this.t,
      (['gold', 'silver', 'count'] as const).filter(
        (value) => (value !== 'silver' || this.hasSilver()) && (value !== 'gold' || this.hasGold()),
      ),
      'reports.metric',
    ),
  );

  /**
   * Whether the floating pill has anything to hold.
   *
   * Both of its controls can drop out independently — the metric selector when a jeweler holds one
   * unit and never counts, the dimension selector while the twelve-month section is still gated —
   * and a fixed-price-only tenant in its first fortnight loses both at once. The panel is what carries
   * the border, the shadow and the raised surface, so without this it painted an empty pill fixed
   * over the bottom of the viewport, with the page still reserving the space beneath it.
   */
  protected readonly hasFloatingSelectors = computed(
    () => this.metricOptions().length > 1 || !this.isCollecting(),
  );

  protected readonly grainOptions = computed(() =>
    labelledOptions(this.t, ['week', 'month'] as const, 'reports.granularity'),
  );

  protected readonly rhythmOptions = computed(() =>
    labelledOptions(this.t, ['hour', 'weekday'] as const, 'reports.rhythm'),
  );

  // ============================================================
  // Windows
  // ============================================================

  /** The plotted half: the most recent 12 buckets. */
  private readonly current = computed(() => this.sales().monthly.slice(-MONTHS_PLOTTED));

  /** The comparison half: the 12 before those, index-aligned with {@link current}. */
  private readonly previous = computed(() => this.sales().monthly.slice(0, -MONTHS_PLOTTED));

  private readonly today = computed(() => toDayNumber(this.sales().periodStarts.day));

  /**
   * Where the year before stood on this day of its year — every badge's baseline.
   *
   * The plotted window's last month is still running: on 11 October it holds eleven days. Set beside
   * the whole of the October before, every tile read some 8% down for the first third of each month
   * while nothing had changed — past the colour band, so it turned red. So the eleven complete months
   * stand against their twins, and the month still running against the same days of its twin a year
   * earlier, read off the daily series: its 400 days reach back past the first of that month whatever
   * the date. The figure the badge sits under is the plotted year as it stands today, so both sides
   * now end on the same day.
   */
  private readonly yearBefore = computed<Totals>(() => {
    const today = this.today();
    const completeMonths = sumTotals(this.previous().slice(0, -1).map(measuresOf));
    const runningMonth = sumRange(this.soldPoints(), {
      from: yearEarlier(startOfMonth(today)),
      to: yearEarlier(today),
    });

    return addTotals(completeMonths, runningMonth);
  });

  /** Derived once here and handed to {@link RateStrip}, which reads the same two series. */
  protected readonly soldPoints = computed(() => salesPoints(this.sales().daily));

  /** Null — not empty — while the inventory half is still in flight. See `RateStrip.addedPoints`. */
  protected readonly addedPoints = computed(() => {
    const dailyAdded = this.inventory()?.dailyAdded;

    return dailyAdded === undefined ? null : intakePoints(dailyAdded);
  });

  /**
   * Month names come from the client, never the server: the response is cached per tenant rather
   * than per language, so a server-formatted month would serve the first caller's language to the
   * whole tenant for a quarter of an hour.
   *
   * Formatted in UTC because the buckets are UTC calendar months — letting the browser's zone apply
   * would push the first of the month into the previous one west of Greenwich.
   */
  protected readonly monthLabels = computed(() =>
    this.current().map((m) =>
      formatDate(Date.UTC(m.year, m.month - 1, 1), 'MMM yy', this.locale, 'UTC'),
    ),
  );

  /**
   * Below this the twelve-month section is replaced by an explanation — see {@link MIN_SALES}.
   *
   * The rate strip above deliberately renders anyway: a pace is true from a tenant's first month, and
   * it is the only figure on this screen a brand-new tenant could read at all.
   *
   * Measured over {@link current} and not the whole 24-month response, because that is the window
   * every figure below it covers: the server's scalar totals, the ranking table's shares and the
   * near trend line are all the displayed twelve. A tenant that sold well in the older half and
   * nothing since would otherwise clear this gate and then render zeros throughout — the exact state
   * the gate exists to catch.
   */
  protected readonly isCollecting = computed(() => {
    const months = this.current();
    const sold = months.reduce((sum, m) => sum + m.saleCount, 0);

    // A second active month is the cheapest proxy for "more than a month of history": every sale
    // landing in one bucket means at most 31 days of it, however many there are.
    return sold < MIN_SALES || months.filter((m) => m.saleCount > 0).length < 2;
  });

  // ============================================================
  // Headline
  // ============================================================

  protected readonly summaryCards = computed<SummaryCardData[]>(() => {
    const report = this.sales();
    const badgeLabel = this.t('reports.vsPreviousYear');
    const window = this.t('reports.last12Months');
    // The two has cards spend each piece's işçilik, exactly as the stock cards do on the other half
    // of this dashboard — a jeweler comparing "satılan has altın" against what a fiş or a rate board
    // says has to know which of the two figures it is. Said on the card, not left to the guide.
    const withWorkmanship = this.t('reports.hasIncludesWorkmanship');

    const card = (
      title: string,
      value: number,
      metric: SalesMetric,
      icon: string,
      caveat?: string,
    ): SummaryCardData => {
      const change = percentChange(value, this.yearBefore()[metric]);

      // No baseline, no percentage: a jump from zero is not "+100%", it is a first year — and then
      // the window takes the caption instead, which is the more useful of the two. A caveat about
      // what the figure measures outranks neither and joins whatever is there, the way the stock
      // cards' own subtitle carries both halves.
      const caption = [caveat, change === null ? window : undefined].filter(Boolean);

      return {
        title,
        value,
        valueKind: valueKindOf(metric),
        icon,
        badge: deltaBadge(change, badgeLabel),
        subtitle: caption.length > 0 ? caption.join(' · ') : undefined,
      };
    };

    return [
      // Has gold leads, matching the metric the page now opens on.
      //
      // No tile here carries a colour of its own: every tile on this screen is one kind of reading,
      // and a hue per tile said "these are different kinds of thing" about ten of them — and left
      // nothing for the change badge to say with colour.
      ...(this.hasGold()
        ? [
            card(
              this.t('reports.soldGold'),
              report.totalFineValueGoldGrams,
              'gold',
              'pi-chart-bar',
              withWorkmanship,
            ),
          ]
        : []),
      ...(this.hasSilver()
        ? [
            card(
              this.t('reports.soldSilver'),
              report.totalFineValueSilverGrams,
              'silver',
              'pi-chart-bar',
              withWorkmanship,
            ),
          ]
        : []),
      card(this.t('reports.soldCount'), report.totalSaleCount, 'count', 'pi-shopping-cart'),
      // The per-period averages that used to sit here now live on the rate strip, where the
      // day/week/month selector can drive them — a baseline is only useful in the same grain as the
      // figure it is a baseline for.
      ...(report.averageDaysToSell === null || report.averageDaysToSell === undefined
        ? []
        : [
            {
              // No delta badge here on purpose: fewer days is better, so a falling number would
              // draw a red down arrow for the best thing that can happen to a jeweler's stock.
              title: this.t('reports.avgDaysToSell'),
              value: report.averageDaysToSell,
              subtitle: window,
              icon: 'pi-clock',
            },
          ]),
    ];
  });

  // ============================================================
  // Trend
  // ============================================================

  /**
   * The plotted window over the one before it, on the same axis — or, at weekly grain, the last
   * half-year on its own.
   *
   * At month grain the two lines share the x labels deliberately: laid on top of each other the
   * seasonal curve cancels out and what is left is the real difference. A point under "Jun 26"
   * therefore reads as June 2026 on the near line and June 2025 on the far one.
   *
   * **The weekly view carries no comparison line.** Week 33 of last year is not the same trading
   * week as week 33 of this one — the moving feasts that drive a jeweler's year drift across the
   * calendar — so the pairing that makes the monthly chart honest makes the weekly one noise.
   *
   * **Area rather than line, and only here.** What this chart carries is a quantity that accumulates
   * — grams sold in a month — so the ground under the line is part of the reading; the mix chart's
   * seven crossing series and the rhythm chart's columns are not. The comparison year stays a dashed
   * line for the reason {@link ChartSeries.comparison} gives: two filled areas over each other read
   * as a third colour and lose both outlines.
   */
  protected readonly trendConfig = computed<MultiSeriesConfig>(() => {
    const metricLabel = this.t(`reports.metric.${this.metric()}`);

    if (this.grain() === 'week') {
      const weeks = weeklyBuckets(this.soldPoints(), this.today(), TREND_WEEKS);

      return {
        title: this.t('reports.trendTitle', { metric: metricLabel }),
        type: 'area',
        labelSeries: [],
        categories: weeks.map((w) => this.weekLabel(w.start)),
        series: [{ name: metricLabel, data: weeks.map((w) => w[this.metric()]) }],
      };
    }

    const value = MONTH_VALUE[this.metric()];

    return {
      title: this.t('reports.trendTitle', { metric: metricLabel }),
      type: 'area',
      categories: this.monthLabels(),
      // Values are printed on the near line only. Labelling both would put two numbers at every x
      // position, overlapping wherever the lines cross; the far line stays one crosshair away.
      labelSeries: [0],
      series: [
        { name: this.t('reports.last12Months'), data: this.current().map(value) },
        // Kept even when it is flat on zero. That reads as clutter, but it is the honest picture for
        // a tenant in its first year — and a line that appears only once there is history to show
        // would leave the reader unsure whether the comparison is missing or merely empty.
        {
          name: this.t('reports.previous12Months'),
          data: this.previous().map(value),
          comparison: true,
        },
      ],
    };
  });

  // ============================================================
  // Calendar
  // ============================================================

  /**
   * The calendar's geometry and every label on it — everything except the figure in each cell.
   *
   * Split from {@link calendarConfig} because none of it depends on the metric, and rebuilding it on
   * every metric click meant 364 `formatDate` calls for the cell dates plus 364 more for the column
   * keys, twice over, to change 364 numbers. The column key is per *column*: 52 distinct ISO dates
   * were being formatted once per cell. The month ticks are resolved here too, so the axis formatter
   * below is a map lookup rather than a seven-day scan per column on every redraw.
   */
  private readonly calendarCells = computed(() => {
    const grid = calendarGrid(this.soldPoints(), this.today(), CALENDAR_DAYS);
    const weekIso = grid.weekStarts.map((start) => this.isoDate(start));

    return {
      rows: grid.rows.map((row, weekday) => ({
        name: formatDate(toDate(REFERENCE_MONDAY + weekday), 'EEEEEE', this.locale, 'UTC'),
        // `label` is the cell's date, and it is built here rather than in the card because only this
        // side knows both halves: `weekday` is the row's index *before* the reverse below, so the
        // column's Monday plus that offset is the day the cell stands for.
        cells: row.map((cell, week) => ({
          cell,
          x: weekIso[week],
          label: formatDate(
            toDate(grid.weekStarts[week] + weekday),
            'd MMMM yyyy, EEEE',
            this.locale,
            'UTC',
          ),
        })),
      })),
      // One month name per month rather than fifty-two dates, on whichever column holds that
      // month's first day — resolved once per column instead of per formatter call.
      monthTicks: new Map(
        grid.weekStarts.map((start, week) => [weekIso[week], this.monthTick(start)]),
      ),
    };
  });

  /**
   * A year of trading as seven weekday rows across fifty-two week columns — the shape that answers
   * "when do we actually sell" at a glance, and where the best day of the year is a single dark cell.
   *
   * Rows are reversed because ApexCharts stacks the first series at the bottom: handing it Sunday
   * first puts Monday on top, which is the order a week is read in.
   */
  protected readonly calendarConfig = computed<HeatmapConfig>(() => {
    const { rows, monthTicks } = this.calendarCells();
    const metric = this.metric();

    return {
      title: this.t('reports.calendarTitle', {
        metric: this.t(`reports.metric.${metric}`),
      }),
      type: 'heatmap',
      // A grid of colours has nowhere else to say what it measures, and its tooltip is the only
      // place a single day's figure is ever spelled out.
      unit: this.t(metric === 'count' ? 'common.pieceUnit' : 'common.gramUnit'),
      // What a cell is, in this screen's terms. The card pairs it with the real band boundaries,
      // which is the half only it can answer.
      help: this.t('reports.calendarHelp'),
      emptyLabel: this.t('reports.calendarNoSales'),
      // 13px a week, so the card swipes on a phone rather than drawing the year at 5.8px a week —
      // the size at which this stopped being a calendar and became a smear. Chosen so the scroll
      // stops the moment there is room: 52 columns come to 689px, which a tablet's card already
      // clears, so only phone-width screens ever scroll. The same call GitHub's contribution graph
      // makes for the same grid.
      minPointWidth: 13,
      // Only `y` is rebuilt per metric; everything else rides in from {@link calendarCells}.
      series: rows
        .map((row) => ({
          name: row.name,
          data: row.cells.map(({ cell, x, label }) => ({ x, y: cell[metric], label })),
        }))
        .reverse(),
      xLabel: (x) => monthTicks.get(x) ?? '',
    };
  });

  /**
   * The all-time records under the calendar — how much, and when. Empty until a record exists.
   *
   * **The figure is the record; the date only says which one it was.** These printed the date alone
   * at first, which named the winner without saying what it won by — "En iyi gün: 4 Ağu 2026" is a
   * fact about the calendar, not a record. Both readings ride the same DTO, so this costs nothing
   * beyond printing them.
   */
  protected readonly records = computed(() => {
    const metric = this.metric();
    const set = this.sales().records[RECORD_SET[metric]];

    const line = (
      key: string,
      record: SalesRecordDto | null | undefined,
      dateFormat: string,
      /** Wraps the formatted date where the bare date would be read as the wrong unit of time. */
      phrase?: string,
    ) => {
      if (!record) return null;

      const when = formatDate(toDate(toDayNumber(record.start)), dateFormat, this.locale, 'UTC');

      return {
        label: this.t(key),
        ...this.recordValue(record, metric),
        when: phrase ? this.t(phrase, { date: when }) : when,
      };
    };

    return [
      line('reports.records.bestDay', set.day, 'd MMM yyyy'),
      // A week row carries its Monday, and "8 Haz 2026" printed bare under "En iyi hafta" is read
      // as a day. The month row needs no such help — "Haziran 2026" is already a month.
      line('reports.records.bestWeek', set.week, 'd MMM yyyy', 'reports.records.weekOf'),
      line('reports.records.bestMonth', set.month, 'MMMM yyyy'),
    ].filter((entry) => entry !== null);
  });

  /**
   * A record's size in the selected metric, split from its unit.
   *
   * Two fields rather than one string so the tile can set the unit a step down in size, the way
   * `SummaryCard` prints its own — and so "1.465,81 gr" does not drop its "gr" onto a second line
   * in a 97px tile on a phone.
   */
  private recordValue(record: SalesRecordDto, metric: SalesMetric): MetricReading {
    return metricReading(this.t, this.locale, measuresOf(record), metric);
  }

  // ============================================================
  // Stock flow
  // ============================================================

  /**
   * What came in against what went out, week by week — the one chart on the page that answers
   * whether the case is filling up or emptying.
   *
   * Columns rather than lines: these are two independent quantities measured over the same bucket,
   * not one quantity moving, and a pair of bars is read as "more in than out" without tracing.
   */
  protected readonly flowConfig = computed<MultiSeriesConfig>(() => {
    const metric = this.metric();
    // What left the shelf, not everything sold: intake is barcoded pieces, and a çeyrek sold out of
    // the drawer never came in as one.
    const sold = weeklyBuckets(shelfPoints(this.sales().daily), this.today(), TREND_WEEKS);
    // Drawn as a flat zero series while the inventory half loads, rather than dropping a bar pair
    // out of a chart whose whole point is the comparison.
    const added = weeklyBuckets(this.addedPoints() ?? [], this.today(), TREND_WEEKS);

    return {
      title: this.t('reports.flow.title', { metric: this.t(`reports.metric.${metric}`) }),
      type: 'bar',
      labelSeries: [],
      categories: sold.map((w) => this.weekLabel(w.start)),
      series: [
        { name: this.t('reports.flow.added'), data: added.map((w) => w[metric]) },
        { name: this.t('reports.flow.sold'), data: sold.map((w) => w[metric]) },
      ],
    };
  });

  // ============================================================
  // Rhythm
  // ============================================================

  /**
   * When the tenant actually trades — by hour of the day, or by day of the week.
   *
   * The hourly series arrives in UTC and is shifted here, because the response is cached per tenant
   * and a tenant carries no timezone; the browser is the only party that knows its own offset. The
   * daily buckets everywhere else stay UTC, where a tenant's trading hours keep the two calendars
   * aligned — here the hour *is* the information.
   *
   * The offset is the one covering most of the window rather than today's — see
   * {@link dominantOffsetMinutes} for what a DST transition does to the alternative.
   */
  protected readonly rhythmConfig = computed<MultiSeriesConfig>(() => {
    const metric = this.metric();
    const metricLabel = this.t(`reports.metric.${metric}`);
    const byHour = this.rhythmAxis() === 'hour';

    const buckets: Totals[] = byHour
      ? localHours(
          this.sales().hourly,
          dominantOffsetMinutes(this.today(), this.sales().hourlyDays),
        )
      : weekdayBuckets(this.soldPoints(), {
          from: this.today() - (this.sales().hourlyDays - 1),
          to: this.today(),
        });

    return {
      title: this.t('reports.rhythm.title', {
        metric: metricLabel,
        days: this.sales().hourlyDays,
      }),
      type: 'bar',
      labelSeries: [],
      categories: byHour
        ? buckets.map((_, hour) => `${String(hour).padStart(2, '0')}:00`)
        : buckets.map((_, weekday) =>
            formatDate(toDate(REFERENCE_MONDAY + weekday), 'EEE', this.locale, 'UTC'),
          ),
      series: [{ name: metricLabel, data: buckets.map((bucket) => bucket[metric]) }],
    };
  });

  // ============================================================
  // Mix
  // ============================================================

  /**
   * One line per value of the chosen dimension, over the same twelve months as the trend above.
   *
   * Lines rather than stacked columns, which is a trade taken deliberately: a stack shows the mix
   * *and* the monthly total in one shape, but no single band can be followed by eye because every
   * band's baseline moves with the ones under it. Separate lines give up the total — the chart above
   * already carries it — and buy back the comparison this chart exists for: which category is
   * pulling ahead, and since when.
   *
   * Values are not printed on any line here. At up to seven series over twelve months that would be
   * eighty-four numbers over crossing lines; the crosshair reports all seven at once instead.
   */
  protected readonly mixConfig = computed<MultiSeriesConfig>(() => {
    const months = CHART_SERIES_MONTHS[this.metric()];

    return {
      title: this.t('reports.mixTitle', {
        dimension: this.t(`reports.dimension.${this.dimension()}`),
        metric: this.t(`reports.metric.${this.metric()}`),
      }),
      type: 'line',
      // Up to seven crossing lines need more vertical room than the trend chart's two — the default
      // height crowded the legend against the lowest lines.
      tall: true,
      // The one chart on the page worth zooming: seven lines crossing each other, where narrowing
      // to a quarter is the clearest way to read their order at a given month. The trend chart above
      // carries two lines and needs no such help.
      zoomable: true,
      categories: this.monthLabels(),
      series: this.chartRows().map((row) => ({
        name: row.label,
        data: months(row).slice(-12),
      })),
    };
  });

  /**
   * The chart's own top-6-plus-"Diğer" reduction — see `MAX_CHART_SERIES` in `chart-series-fold.ts`.
   * The ranking table reads {@link dimensionRows} directly and shows every row; only this chart
   * needs fewer, so the fold lives in a pure function this component just labels and calls.
   */
  private readonly chartRows = computed<ChartSeriesRow[]>(() => {
    const dimension = this.dimension();

    return foldForChart(
      this.dimensionRows().map((row) => ({
        ...row,
        label: dimensionLabel(this.t, this.lookup, dimension, row),
      })),
      dimension === 'purity',
      this.t('reports.other'),
    );
  });

  // ============================================================
  // Ranking
  // ============================================================

  private readonly dimensionRows = computed(() => DIMENSION_SERIES[this.dimension()](this.sales()));

  /** The stock half of each ranking row's pair of shares — see {@link stockShares}. */
  private readonly stockShares = computed(() =>
    stockShares(this.inventory(), this.dimension(), this.metric()),
  );

  /**
   * The ranking: each row's sales beside its stock.
   *
   * **Shelf pieces, wherever stock stands behind the dimension** — see `rankedSales`. A row that
   * sold nothing off the shelf has nothing to set beside the case and is not ranked: a çeyrek, or a
   * karat only coins were sold at. {@link offShelfNote} says what that leaves out.
   */
  protected readonly rankingRows = computed<RankingRow[]>(() => {
    const dimension = this.dimension();
    const metric = this.metric();
    const rows = this.dimensionRows()
      .map((row) => ({ row, sold: rankedSales(row, dimension) }))
      .filter(({ sold }) => sold.count > 0);
    const soldTotal = rows.reduce((sum, { sold }) => sum + sold[metric], 0);
    const stock = this.stockShares();

    const share = (part: number, whole: number) => (whole === 0 ? 0 : (part / whole) * 100);

    return rows.map(({ row, sold }) => ({
      label: dimensionLabel(this.t, this.lookup, dimension, row),
      // Gated on the dimension: the server only ever sets this on the seller series, but the flag
      // rides the same DTO the other three dimensions use, and a category cannot resign.
      isDeleted: dimension === 'seller' && row.isDeleted,
      saleCount: sold.count,
      fineValueGoldGrams: sold.gold,
      fineValueSilverGrams: sold.silver,
      salesSharePercent: share(sold[metric], soldTotal),
      // Zero, not null, for a row the inventory side knows nothing about: a category that sold out
      // holds none of the case, which is a fact worth printing. Null is reserved for "this dimension
      // has no stock behind it at all".
      stockSharePercent: stock === null || row.id == null ? null : (stock.get(row.id) ?? 0),
      averageDaysToSell: row.averageDaysToSell ?? null,
    }));
  });

  /**
   * What the ranking leaves out, said under it — or null where it leaves nothing out.
   *
   * The charts above count every sale and this table counts shelf pieces; without the line, a reader
   * adding its rows up finds fewer pieces than the trend sold and cannot know why.
   */
  protected readonly offShelfNote = computed(() => {
    if (this.dimension() === 'seller') return null;

    const count = offShelfCount(this.dimensionRows());

    return count > 0
      ? this.t('reports.rankingOffShelf', { count: formatNumber(count, this.locale, '1.0-0') })
      : null;
  });

  // ============================================================
  // Labels
  // ============================================================

  private isoDate(day: number): string {
    return toDate(day).toISOString().slice(0, 10);
  }

  /** A week column's label: the date its Monday falls on. */
  private weekLabel(start: number): string {
    return formatDate(toDate(start), 'd MMM', this.locale, 'UTC');
  }

  /** The month name for a calendar column that contains a first-of-the-month, else nothing. */
  private monthTick(start: number): string {
    for (let offset = 0; offset < 7; offset++) {
      const date = toDate(start + offset);

      if (date.getUTCDate() === 1) return formatDate(date, 'LLL', this.locale, 'UTC');
    }

    return '';
  }
}
