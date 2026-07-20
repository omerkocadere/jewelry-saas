import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, OnInit } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  InventoryScanType,
  InventoryStockReportDto,
  InventoryStocksClient,
  InventoryStockStatus,
  UserProfileDto,
  UsersClient,
} from '@core/api/api-client';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { getKaratLabel } from '@features/products/product-list/product-helpers';
import { TableState, TableStateDirective } from '@core/ui';
import { LabeledOption } from '@shared/types';
import { FilterPanel, PageHeader } from '@shared/ui';
import { format } from 'date-fns';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePickerModule } from 'primeng/datepicker';
import { MessageModule } from 'primeng/message';
import { MultiSelectModule } from 'primeng/multiselect';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { of } from 'rxjs';

@Component({
  selector: 'app-inventory-scan-list',
  imports: [
    DatePipe,
    DecimalPipe,
    ReactiveFormsModule,
    RouterLink,
    PageHeader,
    FilterPanel,
    ButtonModule,
    Card,
    DatePickerModule,
    MessageModule,
    MultiSelectModule,
    SelectModule,
    TableModule,
    TableStateDirective,
    TagModule,
    TooltipModule,
  ],
  providers: [TableState],
  templateUrl: './inventory-scan-list.html',
})
export class InventoryScanList implements OnInit {
  private readonly api = inject(InventoryStocksClient);
  private readonly usersClient = inject(UsersClient);
  protected readonly lookupData = inject(LookupData);
  protected readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();
  protected readonly karatLabel = getKaratLabel;
  private readonly fb = inject(FormBuilder);
  readonly inventoryTable = inject(TableState<InventoryStockReportDto>);

  readonly filterForm = this.fb.group({
    storeId: [null as number | null],
    // No default — page opens with ALL scans, no date prefilter.
    dateOn: [null as Date | null],
    scanTypes: [[] as InventoryScanType[]],
    statuses: [[] as InventoryStockStatus[]],
    scannedByUserIds: [[] as number[]],
  });

  // Static option lists — labels resolved reactively via t().
  readonly scanTypeOptions = computed<LabeledOption<InventoryScanType>[]>(() => [
    { label: this.t('inventory.scan.type.rfid'), value: 'Rfid' },
    { label: this.t('inventory.scan.type.qrCode'), value: 'QrCode' },
  ]);

  readonly statusOptions = computed<LabeledOption<InventoryStockStatus>[]>(() => [
    { label: this.t('inventory.scan.status.open'), value: 'Open' },
    { label: this.t('inventory.scan.status.closed'), value: 'Closed' },
    { label: this.t('inventory.scan.status.canceled'), value: 'Canceled' },
  ]);

  // Tenant users for the "Scanned By" multiselect.
  // SuperAdmin without tenant context: empty list (acceptable trade-off — no autocomplete here).
  private readonly tenantUsersResource = rxResource<UserProfileDto[], boolean>({
    params: () => this.sessionStore.isTenantAdmin(),
    stream: ({ params: isTenantAdmin }) => {
      if (!isTenantAdmin) return of([] as UserProfileDto[]);
      return this.usersClient.getUsersByTenant(0);
    },
  });

  readonly tenantUsers = computed<UserProfileDto[]>(() =>
    this.tenantUsersResource.hasValue()
      ? (this.tenantUsersResource.value() ?? []).sort((a, b) =>
          a.fullName.localeCompare(b.fullName),
        )
      : [],
  );

  readonly tableItems = computed(() =>
    this.inventoryTable.items().map((scan) => ({
      ...scan,
      isOpen: scan.status === 'Open',
      rowClass: this.resolveRowClass(scan),
      borderClass: this.resolveFirstCellClass(scan),
      matchSeverity: this.getMatchSeverity(scan.matchPercentage),
      statusLabel: this.resolveStatusLabel(scan.status),
      canceledTooltip: this.resolveCanceledTooltip(scan),
    })),
  );

  ngOnInit(): void {
    this.inventoryTable
      .withFilter(this.filterForm)
      .connectSource((f, args) =>
        this.api.getInventoryStockList(
          f.storeId,
          f.dateOn ? format(f.dateOn, 'yyyy-MM-dd') : undefined,
          f.scanTypes && f.scanTypes.length > 0 ? f.scanTypes : undefined,
          f.statuses && f.statuses.length > 0 ? f.statuses : undefined,
          f.scannedByUserIds && f.scannedByUserIds.length > 0 ? f.scannedByUserIds : undefined,
          ...args,
        ),
      );
  }
  
  private isPerfectMatch(scan: InventoryStockReportDto): boolean {
    return (
      scan.stockAtCount > 0 && scan.stockAtCount === scan.foundCount && scan.surplusCount === 0
    );
  }

  private resolveRowClass(scan: InventoryStockReportDto): string {
    if (scan.status === 'Canceled') return 'bg-surface-100 text-surface-500 opacity-75';
    if (this.isPerfectMatch(scan)) return 'bg-green-50';
    if (scan.missingCount > 0) return 'bg-red-50';
    if (scan.surplusCount > 0) return 'bg-yellow-50';
    return '';
  }

  private resolveFirstCellClass(scan: InventoryStockReportDto): string {
    if (scan.status === 'Canceled') return 'border-l-4 border-l-surface-400';
    if (this.isPerfectMatch(scan)) return 'border-l-4 border-l-green-500';
    if (scan.missingCount > 0) return 'border-l-4 border-l-red-500';
    if (scan.surplusCount > 0) return 'border-l-4 border-l-yellow-500';
    return '';
  }

  private getMatchSeverity(percentage: number): 'success' | 'warn' | 'danger' | 'secondary' {
    if (percentage === 100) return 'success';
    if (percentage >= 70) return 'warn';
    if (percentage > 0) return 'danger';
    return 'secondary';
  }

  private resolveStatusLabel(status: InventoryStockStatus | null | undefined): string {
    if (!status) return '';
    switch (status) {
      case 'Open':
        return this.t('inventory.scan.status.open');
      case 'Closed':
        return this.t('inventory.scan.status.closed');
      case 'Canceled':
        return this.t('inventory.scan.status.canceled');
      default:
        return '';
    }
  }

  protected statusSeverity(
    status: InventoryStockStatus | null | undefined,
  ): 'success' | 'secondary' | 'danger' | 'info' {
    switch (status) {
      case 'Open':
        return 'success';
      case 'Closed':
        return 'secondary';
      case 'Canceled':
        return 'danger';
      default:
        return 'info';
    }
  }

  private resolveCanceledTooltip(scan: InventoryStockReportDto): string {
    if (scan.status !== 'Canceled') return '';
    if (scan.canceledReason === 'Timeout' || scan.autoCanceled) {
      return this.t('inventory.scan.canceledReason.timeout');
    }
    return this.t('inventory.scan.canceledReason.manual');
  }
}
