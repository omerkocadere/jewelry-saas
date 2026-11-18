import { formatDate } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, model, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type {
  GetInvoicePulseParams,
  GetProfitReportParams,
  SalesReportDto,
  TenantReportDto,
} from '@core/api/models';
import { ReportsService } from '@core/api/reports/reports.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { EarningsPanel } from '@shared/earnings/earnings-panel/earnings-panel';
import { metalsTraded } from '../metals-traded';
import { PeriodBreakdown } from '../period-breakdown/period-breakdown';
import { PeriodChart } from '../period-chart/period-chart';
import { PeriodInvoices } from '../period-invoices/period-invoices';
import { PeriodTable } from '../period-table/period-table';
import { toUtcDate } from '../report-day';
import { intakePoints, PulsePeriod, pulseWindow, salesPoints, sumRange } from '../sales-calendar';
import { SelectorField } from '../selector-field';
import { labelledOptions } from '@shared/utils/labelled-options';
import { SoldItems } from '../sold-items/sold-items';

/**
 * The owner's day: what the tenant did on one day, in its week so far, or in its month so far.
 *
 * One selector, and under it the whole answer in a fixed order — the order the questions are asked
 * in. **How is it going** (the table: revenue, has and pieces beside the day before, the same day a
 * week earlier and the tenant's own pace; then the chart). **What sold, and who sold it** (category and
 * purity; seller against seller, store against store). **Which sales** (the table of them). **What
 * was invoiced**, and **what it earned.**
 *
 * **The counter is not on this page.** How the money arrived by instrument, and what crossed the
 * drawer as goods, are the closing screen's questions — asked of one day and one drawer, where a card
 * total can be checked against a bank statement. Pooled over a week or a month they reconcile against
 * nothing, and the page said "Kasa (Bu ay)" over cards of that kind with the invoices and the
 * earnings beneath, which are not the till. Gün Sonu is one link away under "Diğer raporlar".
 *
 * **The day is the report's, not this component's.** The sales report arrives already read as of a
 * day — today, live, or any day that has ended — and everything here follows the boundaries it
 * carries (`periodStarts`). So "Gün / Hafta / Ay" are that day, its week up to it and its month up to
 * it, and no date is ever computed on this side.
 *
 * **One source: the completed fişler.** A sale is a goods line on a completed fiş — a ring off the
 * shelf or two çeyrek out of the drawer — and the sales blocks, the invoices and the earnings all
 * read those same documents.
 *
 * **The header's refresh reaches every period-scoped request through {@link reload}** — the earnings'
 * and the invoices' are made here, the sold lines' by the table that pages them. The comparison
 * table, the chart and the lists issue none: they are arithmetic on the report the page already
 * holds.
 */
@Component({
  selector: 'app-period-panel',
  host: { class: 'block' },
  imports: [
    EarningsPanel,
    PeriodBreakdown,
    PeriodChart,
    PeriodInvoices,
    PeriodTable,
    SelectorField,
    SoldItems,
  ],
  templateUrl: './period-panel.html',
})
export class PeriodPanel {
  /** The sales report, already read as of the day on screen. */
  readonly sales = input.required<SalesReportDto>();

  /**
   * The inventory half — for the intake line, and for which metal a tenant that has sold nothing yet
   * holds. Null while it is still on its way.
   */
  readonly inventory = input.required<TenantReportDto | null>();

  /** The store the page is narrowed to, or `undefined` for the whole tenant. */
  readonly storeId = input.required<number | undefined>();

  /**
   * The report is read as it stands now, not as of a day that has ended. Decides the wording — "Bugün"
   * against the day's date — and whether falling short of an earlier stretch is a verdict yet.
   */
  readonly live = input.required<boolean>();

  private readonly reports = inject(ReportsService);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /**
   * Gün, Hafta or Ay — a model the page holds, not state of this panel's own. Kept across a change of
   * day on purpose: a reader stepping back through the weeks is still reading weeks. The page reads
   * null while another day's report is on its way and this panel is not drawn meanwhile, so a period
   * kept here started again on "Gün" at every step.
   *
   * No `linkedSignal` anywhere for it: all three periods are always valid. A tenant with no sales this
   * week still has a "this week" — it is nought.
   */
  readonly period = model<PulsePeriod>('day');

  protected readonly periodOptions = computed(() =>
    labelledOptions(this.t, ['day', 'week', 'month'] as const, 'reports.period.tab'),
  );

  /** Derived once and handed to the table and the chart, which fold the same series. */
  protected readonly soldPoints = computed(() => salesPoints(this.sales().daily));

  /**
   * A metal the tenant does not sell gets no column and no button — see {@link metalsTraded}.
   *
   * Equal by value: the rule answers with a new object for every report it is asked about, and a
   * refreshed report that sells the same metals is no change to the table's columns or to the
   * measure the chart was left on.
   */
  protected readonly metals = computed(() => metalsTraded(this.sales(), this.inventory()), {
    equal: (a, b) => a.gold === b.gold && a.silver === b.silver,
  });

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
   * The same period as day numbers — what the two folds below cut a daily series on. The dates of
   * {@link window} are what the requests ask for; these are what the arithmetic adds over.
   */
  private readonly range = computed(() => pulseWindow(this.period(), this.sales().periodStarts));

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

    return added === undefined ? null : sumRange(intakePoints(added), this.range());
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
  protected readonly soldCount = computed(() => sumRange(this.soldPoints(), this.range()).count);

  private readonly soldItems = viewChild(SoldItems);

  // ============================================================
  // What it earned
  // ============================================================

  // Toast suppressed on every request below: each failure is shown where its figures would have
  // been, and without this the same failure would reach the reader twice.
  //
  // Both read the period as its dates, one string at a time, and never `window()` or the report
  // itself. This panel stays on screen through a refresh and is handed a new report cut on the same
  // days: read as strings, nothing here has changed and the reload the header asked for is the only
  // request. Read as an object — a new one for every report — the report landing would be a change
  // of question: the figures on screen dropped, that reload aborted, and a second request sent.
  private readonly profitResource = rxResource({
    params: () => ({ from: this.from(), to: this.to(), storeId: this.storeId() }),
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

  /**
   * Whether the period holds no fiş at all — which takes the earnings block away with it. Four tiles
   * of 0,000 has under three empty rankings read as a request that failed. The report's own count,
   * so the block that would have said "nothing earned" is the one that decides it is not drawn.
   */
  protected readonly isEmptyPeriod = computed(() => this.profit()?.totals.documentCount === 0);

  // ============================================================
  // What was invoiced
  // ============================================================

  // All three periods ride one response, so the selector issues no request here — only the day does,
  // read by the server exactly as the sales report's is. `to()` is that day: every period ends on
  // the day the report was read as of.
  private readonly invoiceResource = rxResource({
    params: () => ({
      storeId: this.storeId(),
      asOf: this.live() ? undefined : this.to(),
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
      this.profitResource.isLoading() ||
      this.invoiceResource.isLoading(),
  );

  /** Asks all three again. The page's refresh calls this beside its own two reports. */
  reload(): void {
    this.soldItems()?.reload();
    this.profitResource.reload();
    this.invoiceResource.reload();
  }

  protected reloadProfit(): void {
    this.profitResource.reload();
  }

  protected reloadInvoices(): void {
    this.invoiceResource.reload();
  }
}
