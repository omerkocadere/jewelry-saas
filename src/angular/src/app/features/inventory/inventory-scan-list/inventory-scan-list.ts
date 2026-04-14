import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, OnInit } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { InventoryStocksClient, InventoryStockSummaryDto } from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { TableState, TableStateDirective } from '@core/ui';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePickerModule } from 'primeng/datepicker';
import { MessageModule } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';

@Component({
  selector: 'app-inventory-scan-list',
  imports: [
    DatePipe,
    DecimalPipe,
    ReactiveFormsModule,
    RouterLink,
    PageHeaderComponent,
    ButtonModule,
    Card,
    DatePickerModule,
    MessageModule,
    SelectModule,
    TableModule,
    TableStateDirective,
    TagModule,
  ],
  providers: [TableState],
  templateUrl: './inventory-scan-list.html',
})
export class InventoryScanList implements OnInit {
  private readonly api = inject(InventoryStocksClient);
  protected readonly lookupData = inject(LookupDataService);
  protected readonly t = injectT();

  private readonly fb = inject(FormBuilder);
  readonly inventoryTable = inject(TableState<InventoryStockSummaryDto>);

  readonly filterForm = this.fb.group({
    storeId: [null as number | null],
    dateOn: [new Date() as Date | null],
  });

  readonly tableItems = computed(() =>
    this.inventoryTable.items().map((scan) => ({
      ...scan,
      rowClass: this.resolveRowClass(scan),
      matchSeverity: this.getMatchSeverity(scan.matchPercentage),
    })),
  );

  ngOnInit(): void {
    this.inventoryTable
      .withFilter(this.filterForm)
      .connectSource((f, args) =>
        this.api.getInventoryStockList(
          f.storeId,
          f.dateOn
            ? `${f.dateOn.getFullYear()}-${String(f.dateOn.getMonth() + 1).padStart(2, '0')}-${String(f.dateOn.getDate()).padStart(2, '0')}`
            : undefined,
          ...args,
        ),
      );
  }

  onRefresh(): void {
    this.inventoryTable.reload();
  }

  private resolveRowClass(scan: InventoryStockSummaryDto): string {
    const isPerfectMatch =
      scan.stockAtCount != null &&
      scan.stockAtCount === scan.foundCount &&
      scan.stockAtCount === scan.scannedCount;
    if (isPerfectMatch) return 'bg-green-50';
    if ((scan.missingCount ?? 0) > 0) return 'bg-red-50';
    if ((scan.surplusCount ?? 0) > 0) return 'bg-yellow-50';
    return '';
  }

  private getMatchSeverity(
    percentage: number | null | undefined,
  ): 'success' | 'warn' | 'danger' | 'secondary' {
    if (percentage == null) return 'secondary';
    if (percentage >= 90) return 'success';
    if (percentage >= 70) return 'warn';
    return 'danger';
  }
}
