import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import { InventoryStocksService } from '@core/api/inventory-stocks/inventory-stocks.service';
import type {
  GetInventoryStockListParams,
  InventoryScanType,
  InventoryStockReportDto,
  InventoryStockStatus,
  UserSearchDto,
} from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { TableState, TableStateDirective } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { LabeledOption } from '@shared/types';
import { EmptyState, FilterPanel, GuideDrawer, LoadError, PageHeader, UserName } from '@shared/ui';
import { getKaratLabel } from '@shared/utils/product-helpers';
import { format } from 'date-fns';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePickerModule } from 'primeng/datepicker';
import { MessageModule } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { Tooltip } from 'primeng/tooltip';

@Component({
  selector: 'app-inventory-scan-list',
  imports: [
    ButtonDirective,
    Card,
    DatePickerModule,
    DatePipe,
    DecimalPipe,
    EmptyState,
    FilterPanel,
    GuideDrawer,
    LoadError,
    MessageModule,
    PageHeader,
    RouterLink,
    SIGNAL_FORM,
    SelectModule,
    TableModule,
    TableStateDirective,
    TagModule,
    Tooltip,
    UserName,
  ],
  providers: [TableState],
  templateUrl: './inventory-scan-list.html',
})
export class InventoryScanList {
  private readonly api = inject(InventoryStocksService);
  protected readonly lookupData = inject(LookupData);
  protected readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();
  protected readonly karatLabel = getKaratLabel;
  readonly inventoryTable = inject(TableState<InventoryStockReportDto>);

  // A factory, not a constant: `clear` hands the result straight to the model, so a shared object
  // would let one screen's cleared arrays alias the next one's.
  private static defaults() {
    return {
      storeId: null as number | null,
      // No default — page opens with ALL scans, no date prefilter.
      dateOn: null as Date | null,
      scanTypes: [] as InventoryScanType[],
      statuses: [] as InventoryStockStatus[],
      scannedByUserIds: [] as number[],
    };
  }

  /** The model *is* the criteria — `connectSource` takes a plain Signal, so no bridge is needed. */
  private readonly criteria = signal(InventoryScanList.defaults());
  protected readonly filterForm = form(this.criteria);

  constructor() {
    this.inventoryTable.connectSource({
      criteria: this.criteria,
      clear: () => this.criteria.set(InventoryScanList.defaults()),
      params: (f, page): GetInventoryStockListParams => ({
        ...page,
        StoreId: f.storeId,
        DateOn: f.dateOn ? format(f.dateOn, 'yyyy-MM-dd') : undefined,
        ScanTypes: f.scanTypes?.length ? f.scanTypes : undefined,
        Statuses: f.statuses?.length ? f.statuses : undefined,
        ScannedByUserIds: f.scannedByUserIds?.length ? f.scannedByUserIds : undefined,
      }),
      // Suppressed because the template renders the failure inline — otherwise one failed page
      // reaches the user twice.
      fetch: (params) => this.api.getInventoryStockList(params, suppressErrors()),
    });
  }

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

  // Tenant users for the "Scanned By" multiselect. LookupData already prefetches the same
  // `getUsersByTenant(0)` list, so this reads it instead of issuing a second identical request.
  //
  // The gate must be the *same* predicate LookupData preloads on — `canManageStore()`, not
  // `isTenantAdmin()`. A StockOfficer passes the first and fails the second, so narrowing it here
  // emptied a multiselect whose data was already sitting in memory. A SuperAdmin has no tenant
  // context on this screen, so the list stays empty for them (no autocomplete fallback here).
  readonly tenantUsers = computed<UserSearchDto[]>(() =>
    this.sessionStore.canManageStore()
      ? [...this.lookupData.users()].sort((a, b) => a.fullName.localeCompare(b.fullName))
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
      statusSeverity: this.getStatusSeverity(scan.status),
      canceledTooltip: this.resolveCanceledTooltip(scan),
    })),
  );

  private isPerfectMatch(scan: InventoryStockReportDto): boolean {
    return (
      scan.stockAtCount > 0 && scan.stockAtCount === scan.foundCount && scan.surplusCount === 0
    );
  }

  private resolveRowClass(scan: InventoryStockReportDto): string {
    if (scan.status === 'Canceled') return 'bg-emphasis text-muted-color opacity-75';
    if (this.isPerfectMatch(scan)) return 'bg-accent-success-surface';
    if (scan.missingCount > 0) return 'bg-accent-error-surface';
    if (scan.surplusCount > 0) return 'bg-accent-warn-surface';
    return '';
  }

  private resolveFirstCellClass(scan: InventoryStockReportDto): string {
    if (scan.status === 'Canceled') return 'border-l-4 border-l-muted';
    if (this.isPerfectMatch(scan)) return 'border-l-4 border-l-accent-success-surface-edge';
    if (scan.missingCount > 0) return 'border-l-4 border-l-accent-error-surface-edge';
    if (scan.surplusCount > 0) return 'border-l-4 border-l-accent-warn-surface-edge';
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

  private getStatusSeverity(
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
