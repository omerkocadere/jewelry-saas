import { DatePipe, DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { InventoryStocksClient, InventoryScanReportDto } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { PageHeaderComponent, SummaryCard, SummaryCardData } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TabsModule } from 'primeng/tabs';
import { TagModule } from 'primeng/tag';
import { throwError } from 'rxjs';

@Component({
  selector: 'app-inventory-scan-report',
  imports: [
    DatePipe,
    DecimalPipe,
    NgTemplateOutlet,
    RouterLink,
    PageHeaderComponent,
    SummaryCard,
    ButtonModule,
    SkeletonModule,
    TableModule,
    TabsModule,
    TagModule,
  ],
  templateUrl: './inventory-scan-report.html',
})
export class InventoryScanReport {
  private readonly api = inject(InventoryStocksClient);
  protected readonly t = injectT();

  // Route param — Angular 21 input binding
  id = input.required<string>();

  // Data loading
  private readonly resource = rxResource<InventoryScanReportDto | null, { id: string }>({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => {
      const numId = Number(params.id);
      if (Number.isNaN(numId)) return throwError(() => new Error('Invalid report ID'));
      return this.api.getInventoryScanReport(numId);
    },
  });

  report = computed(() => (this.resource.hasValue() ? this.resource.value() : undefined));
  isLoading = computed(() => this.resource.isLoading());
  hasError = computed(() => this.resource.error() !== undefined);

  // Summary cards
  summaryCards = computed<SummaryCardData[]>(() => {
    const r = this.report();
    if (!r) return [];

    return [
      {
        title: this.t('inventory.report.totalActive'),
        value: r.totalActiveInStore,
        icon: 'pi-box',
        iconColor: 'sky',
      },
      {
        title: this.t('inventory.report.totalScanned'),
        value: r.totalScanned,
        icon: 'pi-wifi',
        iconColor: 'amber',
      },
      {
        title: this.t('inventory.report.found'),
        value: r.foundCount,
        icon: 'pi-check-circle',
        iconColor: 'emerald',
      },
      {
        title: this.t('inventory.report.missing'),
        value: r.missingCount,
        icon: 'pi-times-circle',
        iconColor: 'red',
      },
      {
        title: this.t('inventory.report.matchPercent'),
        value: r.matchPercentage,
        subtitle: `${r.foundCount} / ${r.totalActiveInStore}`,
        icon: 'pi-percentage',
        iconColor: 'violet',
      },
    ];
  });
}
