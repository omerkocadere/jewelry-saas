import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, OnInit } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { InventoryStocksClient, InventoryStockSummaryDto } from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { TableState, TableStateDirective } from '@core/ui';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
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
  });

  ngOnInit(): void {
    this.inventoryTable
      .withFilter(this.filterForm)
      .connectSource((f, args) => this.api.getInventoryStockList(f.storeId, ...args));
  }

  onRefresh(): void {
    this.inventoryTable.reload();
  }

  getMatchSeverity(percentage: number | null | undefined): 'success' | 'warn' | 'danger' | 'secondary' {
    if (percentage == null) return 'secondary';
    if (percentage >= 90) return 'success';
    if (percentage >= 70) return 'warn';
    return 'danger';
  }
}
