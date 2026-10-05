import { formatDate } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, signal, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import type {
  GetInvoicePulseParams,
  GetProfitReportParams,
  GetSummaryParams,
  SalesReportDto,
  TenantReportDto,
} from '@core/api/models';
import { ReportsService } from '@core/api/reports/reports.service';
import { SalesService } from '@core/api/sales/sales.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { heldValue, valueOr } from '@core/utils/resource-value';
import { EarningsPanel } from '@features/pos/day-summary/earnings-panel/earnings-panel';
import { GoodsFlow } from '@features/pos/day-summary/goods-flow/goods-flow';
import { MoneyFlow } from '@features/pos/day-summary/money-flow/money-flow';
import { LoadError } from '@shared/ui';
import { Skeleton } from 'primeng/skeleton';
import { metalsTraded } from '../metals-traded';
import { PeriodBreakdown } from '../period-breakdown/period-breakdown';
import { PeriodChart } from '../period-chart/period-chart';
import { PeriodInvoices } from '../period-invoices/period-invoices';
import { PeriodTable } from '../period-table/period-table';
import { toUtcDate } from '../report-day';
import { intakePoints, PulsePeriod, pulseWindow, salesPoints, sumRange } from '../sales-calendar';
import { SelectorField } from '../selector-field';
import { labelledOptions } from '../selectors';
import { SoldItems } from '../sold-items/sold-items';

/**
 * The owner's day: what happened in the shop on one day, in its week so far, or in its month so far.
 *
 * One selector, and under it the whole answer in a fixed order — the order the questions are asked
 * in. **How is it going** (the table: revenue, has and pieces beside the day before, the same day a
 * week earlier and the shop's own pace; then the chart). **What sold, and who sold it** (category and
 * purity; seller against seller, store against store). **Which sales** (the table of them). **What
 * crossed the counter** (money by instrument; goods out and goods in — the hurda bought beside the
 * pieces sold), **what was invoiced**, and **what it earned.**
 *
 * **The day is the report's, not this component's.** The sales report arrives already read as of a
 * day — today, live, or any day that has ended — and everything here follows the boundaries it
 * carries (`periodStarts`). So "Gün / Hafta / Ay" are that day, its week up to it and its month up to
 * it, and no date is ever computed on this side.
 *
 * **One source: the completed fişler.** A sale is a goods line on a completed fiş — a ring off the
 * shelf or two çeyrek out of the drawer — and the sales blocks, the counter blocks, the invoices and
 * the earnings all read those same documents. The counter keeps its own heading because it answers
 * a different question of them, not because it counts different sales: how the money came in, and
 * what the shop took in as goods.
 *
 * **The header's refresh reaches every period-scoped request through {@link reload}** — the counter's,
 * the earnings' and the invoices' are made here, the sold lines' by the table that pages them. The
 * comparison table, the chart and the lists issue none: they are arithmetic on the report the page
 * already holds.
 */
@Component({
  selector: 'app-period-panel',
  host: { class: 'block' },
  imports: [
    EarningsPanel,
    GoodsFlow,
    LoadError,
    MoneyFlow,
    PeriodBreakdown,
    PeriodChart,
    PeriodInvoices,
    PeriodTable,
    RouterLink,
    SelectorField,
    Skeleton,
    SoldItems,
  ],
  templateUrl: './period-panel.html',
})
export class PeriodPanel {
  /** The sales report, already read as of the day on screen. */
  readonly sales = input.required<SalesReportDto>();

  /**
   * The inventory half — for the intake line, and for which metal a shop that has sold nothing yet
   * holds. Null while it is still on its way.
   */
  readonly inventory = input.required<TenantReportDto | null>();

  /** The store the page is narrowed to, or `undefined` for the whole shop. */
  readonly storeId = input.required<number | undefined>();

  /**
   * The report is read as it stands now, not as of a day that has ended. Decides the wording — "Bugün"
   * against the day's date — and whether falling short of an earlier stretch is a verdict yet.
   */
  readonly live = input.required<boolean>();

  private readonly reports = inject(ReportsService);
  private readonly salesApi = inject(SalesService);
  private readonly lookup = inject(LookupData);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /**
   * A plain signal, not a `linkedSignal`: all three periods are always valid. A shop with no sales
   * this week still has a "this week" — it is nought. Kept across a change of day on purpose: a
   * reader stepping back through the weeks is still reading weeks.
   */
  readonly period = signal<PulsePeriod>('day');

  protected readonly periodOptions = computed(() =>
    labelledOptions(this.t, ['day', 'week', 'month'] as const, 'reports.period.tab'),
  );

  /** Derived once and handed to the table and the chart, which fold the same series. */
  protected readonly soldPoints = computed(() => salesPoints(this.sales().daily));

  /** A metal the shop does not sell gets no column and no button — see {@link metalsTraded}. */
  private readonly metals = computed(() => metalsTraded(this.sales(), this.inventory()));

  protected readonly hasGold = computed(() => this.metals().gold);
  protected readonly hasSilver = computed(() => this.metals().silver);

  // ============================================================
  // The period's days
  // ============================================================

  /**
   * The period as the two dates the requests below ask for, both ends inclusive.
   *
   * **The server's own boundaries** (`periodStarts`), never ones computed here — the figures in the
   * table were cut on them, and a list that opened a day earlier would hold a piece the count above
   * it does not.
   */
  private readonly window = computed(() => {
    const starts = this.sales().periodStarts;

    return { from: starts[this.period()], to: starts.day };
  });

  /**
   * What the period is called on every block of the page — one owner, so no two cards can name it two
   * ways. Read live it is the word a jeweler says ("Bugün", "Bu hafta"); read as of a day that has
   * ended it is the dates themselves, since "today" would name the wrong day.
   */
  protected readonly periodLabel = computed(() => {
    if (this.live()) return this.t(`reports.pulse.${this.period()}`);

    const { from, to } = this.window();
    // Through `toUtcDate`, never the bare string — which the formatter would read in the reader's
    // own zone and print as the day before.
    const day = (iso: string, format: string) =>
      formatDate(toUtcDate(iso), format, this.locale, 'UTC');

    return from === to ? day(to, 'd MMMM') : `${day(from, 'd MMM')} – ${day(to, 'd MMM')}`;
  });

  /**
   * What came into the case over the period, for the line under the table.
   *
   * Null — not nought — while the inventory report is still loading or has failed: a line reading
   * "0 adet" that becomes "18" a second later is worse than one that arrives late.
   */
  protected readonly intake = computed(() => {
    const added = this.inventory()?.dailyAdded;

    return added === undefined
      ? null
      : sumRange(intakePoints(added), pulseWindow(this.period(), this.sales().periodStarts));
  });

  // ============================================================
  // Which sales
  // ============================================================

  /** The period's first and last day, for the table of sold lines — which pages and sorts by itself. */
  protected readonly from = computed(() => this.window().from);
  protected readonly to = computed(() => this.window().to);

  /**
   * How many pieces the figures above count for the period — handed to the table of sold lines, which
   * prints it under its title: a line of two çeyrek is one row there and two pieces here.
   */
  protected readonly soldCount = computed(
    () => sumRange(this.soldPoints(), pulseWindow(this.period(), this.sales().periodStarts)).count,
  );

  private readonly soldItems = viewChild(SoldItems);

  // ============================================================
  // What crossed the counter
  // ============================================================

  // Toast suppressed on every request below: each failure is shown where its figures would have
  // been, and without this the same failure would reach the reader twice.
  private readonly tillResource = rxResource({
    params: () => ({ ...this.window(), storeId: this.storeId() }),
    stream: ({ params }) =>
      this.salesApi.getSummary(
        { From: params.from, To: params.to, StoreId: params.storeId } satisfies GetSummaryParams,
        suppressErrors(),
      ),
  });

  protected readonly till = heldValue(this.tillResource);
  protected readonly tillFailed = computed(() => this.tillResource.status() === 'error');

  /**
   * Whether the period holds no fiş at all — which takes the earnings block away with it. Four tiles
   * of 0,000 has under three empty rankings, beside two cards that have already said nothing crossed
   * the counter, read as a request that failed.
   */
  protected readonly isEmptyPeriod = computed(() => {
    const flow = this.till();

    return flow !== undefined && flow.documentCount === 0 && flow.otherCurrencyDocumentCount === 0;
  });

  // ============================================================
  // What it earned
  // ============================================================

  private readonly profitResource = rxResource({
    params: () => ({ ...this.window(), storeId: this.storeId() }),
    stream: ({ params }) =>
      this.reports.getProfitReport(
        {
          From: params.from,
          To: params.to,
          StoreId: params.storeId,
        } satisfies GetProfitReportParams,
        suppressErrors(),
      ),
  });

  protected readonly profit = valueOr(this.profitResource, null);
  protected readonly profitFailed = computed(() => this.profitResource.status() === 'error');

  /** Store names for the earnings ranking, which travels as ids so a renamed branch still reads right. */
  protected readonly stores = computed(
    () => new Map(this.lookup.stores().map((store) => [store.id, store.name])),
  );

  // ============================================================
  // What was invoiced
  // ============================================================

  // All three periods ride one response, so the selector issues no request here — only the day does,
  // read by the server exactly as the sales report's is.
  private readonly invoiceResource = rxResource({
    params: () => ({
      storeId: this.storeId(),
      asOf: this.live() ? undefined : this.sales().periodStarts.day,
    }),
    stream: ({ params }) =>
      this.reports.getInvoicePulse(
        { StoreId: params.storeId, AsOf: params.asOf } satisfies GetInvoicePulseParams,
        suppressErrors(),
      ),
  });

  protected readonly invoices = valueOr(this.invoiceResource, null);
  protected readonly invoicesFailed = computed(() => this.invoiceResource.status() === 'error');

  // ============================================================
  // Refresh
  // ============================================================

  /** Whether any of this report's own requests is out — the header's refresh waits on it. */
  readonly isLoading = computed(
    () =>
      (this.soldItems()?.loading() ?? false) ||
      this.tillResource.isLoading() ||
      this.profitResource.isLoading() ||
      this.invoiceResource.isLoading(),
  );

  /** Asks all four again. The page's refresh calls this beside its own two reports. */
  reload(): void {
    this.soldItems()?.reload();
    this.tillResource.reload();
    this.profitResource.reload();
    this.invoiceResource.reload();
  }

  protected reloadTill(): void {
    this.tillResource.reload();
  }

  protected reloadProfit(): void {
    this.profitResource.reload();
  }

  protected reloadInvoices(): void {
    this.invoiceResource.reload();
  }
}
