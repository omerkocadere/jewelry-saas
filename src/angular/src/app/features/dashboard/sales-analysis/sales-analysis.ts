import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { SalesReportDto, TenantReportDto } from '@core/api/models';
import { ReportsService } from '@core/api/reports/reports.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { CardGrid, LoadError, PageHeader } from '@shared/ui';
import { SkeletonModule } from 'primeng/skeleton';
import { ReportScope } from '../report-scope';
import { ReportToolbar } from '../report-toolbar/report-toolbar';
import { SalesPanel } from '../sales-panel/sales-panel';

/**
 * The sales analysis screen: the tenant's pace, its year, and what the year was made of.
 *
 * The long view, under Raporlar. It was the middle of the owner's panel, between a day's figures and
 * the stock — and a page that answered "bugün ne oldu" and "son on iki ay nasıl geçti" in one scroll
 * answered neither at a glance.
 *
 * **Two requests, like the panel's.** The analysis is the sales report; the inventory report rides
 * beside it for the three things only it knows — the intake series, each row's share of the case, and
 * whether the tenant holds a metal it has not sold. Each is cached under its own tag, and the screen
 * draws without the second: the stock columns simply arrive late.
 */
@Component({
  selector: 'app-sales-analysis',
  imports: [CardGrid, LoadError, PageHeader, ReportToolbar, SalesPanel, SkeletonModule],
  templateUrl: './sales-analysis.html',
})
export class SalesAnalysis {
  private readonly api = inject(ReportsService);
  protected readonly scope = inject(ReportScope);
  protected readonly t = injectT();

  // Toast suppressed on the sales half: its failure is shown inline, and without this it would reach
  // the reader twice. The inventory half has no inline state of its own — the stock columns, the
  // intake bars and the stock shares simply stay empty — so its failure is left to the interceptor's
  // toast, the one report it gets. Suppressed, an empty stock column read as a fact about the case.
  private readonly salesResource = rxResource<SalesReportDto, { storeId: number | undefined }>({
    params: () => ({ storeId: this.scope.storeId() }),
    stream: ({ params }) => this.api.getSalesReport({ StoreId: params.storeId }, suppressErrors()),
  });

  private readonly inventoryResource = rxResource<TenantReportDto, { storeId: number | undefined }>(
    {
      params: () => ({ storeId: this.scope.storeId() }),
      stream: ({ params }) => this.api.getTenantReport({ StoreId: params.storeId }),
    },
  );

  /**
   * The analysis once there is one, and through a refresh — `reload()` keeps the last answer until
   * the next lands, so the panel and what the reader chose on it (the measure, the dimension, the
   * grain) stay put. Another store is another question, and reads null until it is answered.
   */
  protected readonly sales = valueOr(this.salesResource, null);

  /** Ended in a failure. The status, not `error()`, which a retry keeps until it is answered. */
  protected readonly salesHasError = computed(() => this.salesResource.status() === 'error');

  protected readonly inventory = valueOr(this.inventoryResource, null);

  /** One flag for two requests: the button reloads both, so it stays busy until the slower lands. */
  protected readonly isRefreshing = computed(
    () => this.salesResource.isLoading() || this.inventoryResource.isLoading(),
  );

  protected refresh(): void {
    this.salesResource.reload();
    this.inventoryResource.reload();
  }
}
