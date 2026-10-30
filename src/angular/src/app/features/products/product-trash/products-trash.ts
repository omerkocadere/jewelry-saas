import { DatePipe } from '@angular/common';
import { Component, computed, ElementRef, inject, linkedSignal, signal } from '@angular/core';
import { form, maxLength } from '@angular/forms/signals';
import { Router } from '@angular/router';
import type {
  BulkPermanentDeleteProductsCommand,
  DeletedProductDto,
  EmptyTrashCommand,
  GetDeletedProductsParams,
} from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { PRODUCT_CODE_MAX_LENGTH } from '@core/constants';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import {
  ConfirmDialogHelper,
  TableState,
  TableStateDirective,
  ToastHelper,
  ViewportFit,
} from '@core/ui';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { SIGNAL_FORM } from '@shared/forms';
import {
  EmptyState,
  FilterPanel,
  injectTenantUsers,
  PageHeader,
  TenantAutocomplete,
  UserFilter,
  UserName,
} from '@shared/ui';
import { completeRangeOnly, formatRange, type DateRange } from '@shared/utils/date-range';
import { ButtonDirective } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { DatePickerModule } from 'primeng/datepicker';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule, TagSeverity } from 'primeng/tag';
import { Tooltip } from 'primeng/tooltip';

@Component({
  selector: 'app-products-trash',
  imports: [
    SIGNAL_FORM,
    TableModule,
    ButtonDirective,
    TagModule,
    DatePickerModule,
    SelectModule,
    InputTextModule,
    IconFieldModule,
    InputIconModule,
    CardModule,
    MessageModule,
    FilterPanel,
    EmptyState,
    PageHeader,
    TableStateDirective,
    Tooltip,
    TenantAutocomplete,
    UserFilter,
    UserName,
    ProductDetail,
    DatePipe,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './product-trash.html',
  host: { class: 'block' },
})
export class ProductTrash {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  private readonly api = inject(ProductsService);
  private readonly messageHelper = inject(ToastHelper);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  private readonly router = inject(Router);
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupData);
  readonly trashTable = inject(TableState<DeletedProductDto>);
  protected readonly t = injectT();

  // A factory, not a constant: `clear` hands the result straight to the model, so a shared object
  // would let one screen's cleared arrays alias the next one's.
  private static defaults() {
    return {
      productCode: '',
      storeId: null as number | null,
      tenantId: null as number | null,
      createdAtRange: null as DateRange,
      lastModifiedAtRange: null as DateRange,
      createdByUserIds: [] as number[],
      lastModifiedByUserIds: [] as number[],
    };
  }

  private readonly filters = signal(ProductTrash.defaults());
  /**
   * The one rule a filter needs: `[formField]` rejects a `maxlength` attribute (NG8022), and this
   * rule is what writes the native cap onto the input — a code search box can never usefully hold
   * more than a code.
   */
  protected readonly filterForm = form(this.filters, (path) => {
    maxLength(path.productCode, PRODUCT_CODE_MAX_LENGTH);
  });

  /**
   * What the table filters by. Identical to the model except that a half-picked date range reads as
   * unset — `p-datepicker` emits `[start, null]` after the first click, and without this the badge
   * count and the page reset would both fire on a range the user is still choosing.
   */
  private readonly criteria = computed(() => {
    const f = this.filters();
    return {
      ...f,
      createdAtRange: completeRangeOnly(f.createdAtRange),
      lastModifiedAtRange: completeRangeOnly(f.lastModifiedAtRange),
    };
  });

  private readonly selectedTenantId = computed(() => this.filters().tenantId);

  protected readonly tenantUsers = injectTenantUsers(this.selectedTenantId);

  readonly displayItems = computed(() =>
    this.trashTable.items().map((p) => ({
      ...p,
      remainingDaysText: this.t('productTrash.daysRemaining', { days: p.remainingDays }),
      remainingDaysSeverity: this.getRemainingDaysSeverity(p.remainingDays),
    })),
  );

  readonly gridCount = computed(() => (this.sessionStore.isSuperAdmin() ? 4 : 3));

  /** Dynamic colspan for the empty message row (adjusts for conditional checkbox and store columns). */
  readonly tableColspan = computed(() => {
    let cols = 10; // image + code + category + deletedAt + remaining + created + createdBy + lastModified + lastModifiedBy + actions
    if (this.sessionStore.isAnyAdmin()) cols += 2; // checkbox + store column
    return cols;
  });

  // Detail drawer state
  readonly detailDrawerVisible = signal(false);
  readonly selectedProductId = signal<number | null>(null);

  // linkedSignal: resets to [] automatically whenever items() changes (page/filter change).
  // WritableSignal — PrimeNG [(selection)] can still write to it directly.
  readonly selectedProducts = linkedSignal<DeletedProductDto[], DeletedProductDto[]>({
    source: () => this.trashTable.items(),
    computation: () => [],
  });

  constructor() {
    this.trashTable.connectSource({
      criteria: this.criteria,
      clear: () => this.filters.set(ProductTrash.defaults()),
      params: (f, page): GetDeletedProductsParams => {
        const created = formatRange(f.createdAtRange);
        const lastModified = formatRange(f.lastModifiedAtRange);

        return {
          ...page,
          ProductCode: f.productCode,
          StoreId: f.storeId,
          TenantId: f.tenantId,
          CreatedAfter: created?.after,
          CreatedBefore: created?.before,
          CreatedByUserIds: f.createdByUserIds,
          LastModifiedAfter: lastModified?.after,
          LastModifiedBefore: lastModified?.before,
          LastModifiedByUserIds: f.lastModifiedByUserIds,
        };
      },
      fetch: (params) => this.api.getDeletedProducts(params),
    });
  }

  openDetail(product: DeletedProductDto): void {
    this.selectedProductId.set(product.id);
    this.detailDrawerVisible.set(true);
  }

  restoreProduct(product: DeletedProductDto): void {
    if (!product.canRestore) {
      this.messageHelper.error(
        this.t('productTrash.cannotRestore'),
        this.t('productTrash.expiredPeriod'),
      );
      return;
    }

    this.confirmationHelper.confirmAction(() => this.api.restoreProduct(product.id), {
      message: this.t('productTrash.restoreConfirm', { code: product.code }),
      header: this.t('productTrash.restoreHeader'),
      severity: 'help',
      successMessage: this.t('productTrash.restoreSuccess', { code: product.code }),
      messageHeader: this.t('productTrash.restoreSuccessHeader'),
      onSuccess: () => this.trashTable.reload(),
    });
  }

  permanentDeleteProduct(product: DeletedProductDto): void {
    this.confirmationHelper.confirmDelete(() => this.api.permanentDeleteProduct(product.id), {
      message: this.t('productTrash.permanentDeleteConfirm', { code: product.code }),
      header: this.t('productTrash.permanentDeleteHeader'),
      onSuccess: () => {
        this.trashTable.reload();
      },
    });
  }

  bulkPermanentDelete(): void {
    const selected = this.selectedProducts();
    if (selected.length === 0) return;

    const command: BulkPermanentDeleteProductsCommand = {
      productIds: selected.map((p) => p.id),
    };

    this.confirmationHelper.confirmDelete(() => this.api.bulkPermanentDeleteProducts(command), {
      message: this.t('productTrash.bulkDeleteConfirm', { count: selected.length }),
      header: this.t('productTrash.bulkDeleteHeader'),
      onSuccess: () => this.trashTable.reload(),
    });
  }

  emptyTrash(): void {
    const { storeId, tenantId } = this.filters();
    const command: EmptyTrashCommand = {
      storeId: storeId ?? undefined,
      tenantId: tenantId ?? undefined,
    };

    this.confirmationHelper.confirmDelete(() => this.api.emptyTrash(command), {
      message: this.t('productTrash.emptyTrashConfirm'),
      header: this.t('productTrash.emptyTrashHeader'),
      confirmPhrase: this.t('productTrash.emptyTrashConfirmPhrase'),
      onSuccess: () => this.trashTable.reload(),
    });
  }

  // Same model field as the multiselect, so a picked user survives switching between the two widgets.

  private getRemainingDaysSeverity(remainingDays: number): TagSeverity {
    if (remainingDays > 15) return 'success';
    if (remainingDays > 7) return 'warn';
    return 'danger';
  }
}
