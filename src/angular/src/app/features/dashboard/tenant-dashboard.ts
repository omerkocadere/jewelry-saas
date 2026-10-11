import { formatDate } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, signal, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import type { GetSalesReportParams, SalesReportDto, TenantReportDto } from '@core/api/models';
import { ReportsService } from '@core/api/reports/reports.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { LoadError, PageHeader } from '@shared/ui';
import { Ripple } from 'primeng/ripple';
import { SkeletonModule } from 'primeng/skeleton';
import { DayNavigator } from './day-navigator/day-navigator';
import { PeriodPanel } from './period-panel/period-panel';
import { reportDay, toUtcDate, utcToday } from './report-day';
import { ReportScope } from './report-scope';
import type { PulsePeriod } from './sales-calendar';
import { ReportToolbar } from './report-toolbar/report-toolbar';
import { TodoStrip } from './todo-strip/todo-strip';

/**
 * The reports this page is the short form of — one line each, at the foot of the page. A link's
 * label and its one-line description are the menu's own keys, so the row and the sidebar cannot name
 * a screen two ways.
 */
const OTHER_REPORTS = [
  {
    route: '/sales/summary',
    icon: 'pi-chart-bar',
    label: 'nav.daySummary',
    description: 'nav.desc.daySummary',
  },
  {
    route: '/reports/sales',
    icon: 'pi-chart-line',
    label: 'nav.salesAnalysis',
    description: 'nav.desc.salesAnalysis',
  },
  {
    route: '/reports/stock',
    icon: 'pi-box',
    label: 'nav.stockReport',
    description: 'nav.desc.stockReport',
  },
] as const;

/**
 * The TenantAdmin landing page — "Bugün": what needs doing, and the whole report of one day.
 *
 * Reached through `/home`, not a route of its own: `Home` branches on role and defers this
 * component, so a StoreStaff or StockOfficer never downloads it.
 *
 * **One question, answered whole.** It used to be every report the owner has, top to bottom on one
 * page — a day's pulse, twelve months of trends, the whole stock — and the shop owner's verdict was
 * that everything was there and none of it could be read. The long views are screens of their own
 * under Raporlar now (`SalesAnalysis`, `StockReport`); this page keeps the question it is opened
 * with, and links to the rest.
 *
 * **Any day, not only today.** The day on screen rides the address bar (`?day=2026-10-03`), so a
 * day's report is a link: it can be opened again, sent to someone, and left with the back button.
 * Without it — and for today's own date — the report is read live. For a day that has ended the
 * server reads everything as of it (`AsOf`): its periods open where that day's did and nothing sold
 * since is counted.
 *
 * **Two reports are still fetched**, though only the sales one is drawn: the to-do strip names stock
 * that is running out, and the period table needs the intake series and to know which metal a shop
 * that has sold nothing yet holds. Both are cached server-side and shared with the screens that draw
 * them in full.
 */
@Component({
  selector: 'app-tenant-dashboard',
  imports: [
    DayNavigator,
    LoadError,
    PageHeader,
    PeriodPanel,
    ReportToolbar,
    Ripple,
    RouterLink,
    SkeletonModule,
    TodoStrip,
  ],
  templateUrl: './tenant-dashboard.html',
})
export class TenantDashboard {
  private readonly api = inject(ReportsService);
  private readonly scope = inject(ReportScope);
  private readonly router = inject(Router);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /** `?day=` as `Home` was handed it off the address bar — unchecked, as typed. */
  readonly day = input<string>();

  /** The period block, which holds the requests that follow its selector — see {@link refresh}. */
  private readonly periodPanel = viewChild(PeriodPanel);

  protected readonly storeId = this.scope.storeId;

  protected readonly otherReports = OTHER_REPORTS;

  // ============================================================
  // The day on screen
  // ============================================================

  /**
   * The day the report is read as of — or `null` for today, read live.
   *
   * @see reportDay — which also turns anything that is not a real day that has ended into `null`,
   * since the value comes from the address bar.
   */
  protected readonly asOf = computed(() => reportDay(this.day(), utcToday()));

  /** Read as it stands now: the to-do strip is about now, and so is "not a bad day yet". */
  protected readonly live = computed(() => this.asOf() === null);

  /**
   * "Bugün", or the day itself in full. The heading is where a reader checks which day they are
   * looking at, so a day that is not today is never called by anything but its date.
   */
  protected readonly title = computed(() => {
    const day = this.asOf();

    // Through `toUtcDate`, never the bare string — which the formatter would read in the reader's
    // own zone and print as the day before.
    return day === null
      ? this.t('reports.today.title')
      : formatDate(toUtcDate(day), 'd MMMM yyyy, EEEE', this.locale, 'UTC');
  });

  /**
   * Gün, Hafta or Ay in the period block — held here rather than in the block, which is not drawn
   * while another day's or store's report is on its way. Kept across those on purpose: a reader
   * stepping back through the weeks is still reading weeks.
   */
  protected readonly period = signal<PulsePeriod>('day');

  /** The line under the heading says the same thing in the tense the heading is in. */
  protected readonly subtitle = computed(() =>
    this.t(this.live() ? 'reports.subtitle' : 'reports.today.pastSubtitle'),
  );

  /**
   * Puts a day on the address bar, or takes it off for today. `merge`, so anything else riding the
   * query string stays; `null` removes the parameter rather than writing "null" into it.
   */
  protected goTo(day: string | null): void {
    void this.router.navigate([], { queryParams: { day }, queryParamsHandling: 'merge' });
  }

  // ============================================================
  // Data Loading
  // ============================================================

  // A second resource rather than a wider first one: the two are cached under different tags on the
  // server — entering stock all afternoon must not keep the sales figures cold. The sales half
  // suppresses its toast because it shows its failure inline. The inventory half does not: it has no
  // inline state, and without it the to-do strip loses its stock rows and can read "nothing urgent"
  // over a report that never arrived — so the interceptor's toast is the one thing that says so.
  //
  // The inventory report is always the shop as it stands: what is on the shelf has no "as of". Its
  // intake series is by the day each piece was taken in, which is what lets a past day read its own.
  private readonly reportResource = rxResource<TenantReportDto, { storeId: number | undefined }>({
    params: () => ({ storeId: this.storeId() }),
    stream: ({ params }) => this.api.getTenantReport({ StoreId: params.storeId }),
  });

  private readonly salesResource = rxResource<
    SalesReportDto,
    { storeId: number | undefined; asOf: string | null }
  >({
    params: () => ({ storeId: this.storeId(), asOf: this.asOf() }),
    stream: ({ params }) =>
      this.api.getSalesReport(
        {
          StoreId: params.storeId,
          AsOf: params.asOf ?? undefined,
        } satisfies GetSalesReportParams,
        suppressErrors(),
      ),
  });

  protected readonly report = valueOr(this.reportResource, null);

  /**
   * The sales report once there is one, and through a refresh: `reload()` keeps the last answer
   * until the next lands, so the period block stays on screen — its selector, its page of sold
   * lines and its chart with it — instead of being torn down and rebuilt around the same figures.
   * A change of day or of store is another question, and reads null until it is answered.
   */
  protected readonly sales = valueOr(this.salesResource, null);

  /**
   * The request ended in a failure. The status and not `error()`: a retry keeps the last error
   * until it is answered, and the panel would sit there unchanged under a spinning button instead
   * of giving way to the skeleton.
   */
  protected readonly salesHasError = computed(() => this.salesResource.status() === 'error');

  /**
   * Whether anything on the page is in flight — the header's refresh button spins and disables on
   * this. One flag for every request: the button reloads all of them, so it stays busy until the
   * slowest lands rather than re-enabling while part of the page is still skeletons.
   */
  protected readonly isRefreshing = computed(
    () =>
      this.reportResource.isLoading() ||
      this.salesResource.isLoading() ||
      (this.periodPanel()?.isLoading() ?? false),
  );

  /**
   * Both reports are cached server-side under separate tags, dropped by the mutations that
   * invalidate them — so this picks up a sale another user recorded, and otherwise re-serves the
   * warm copy. That is the point: no cache-busting parameter, or every click would recompute the
   * whole aggregation from the database. The period block's own reads — the sold pieces, the
   * counter, the invoices — are not cached, and are asked again with them.
   */
  protected refresh(): void {
    this.reportResource.reload();
    this.salesResource.reload();
    this.periodPanel()?.reload();
  }
}
