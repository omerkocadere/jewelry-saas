import { CommonModule } from '@angular/common';
import { Component, computed, inject, linkedSignal, OnInit, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import {
  FormBuilder,
  FormControl,
  FormsModule,
  ReactiveFormsModule,
  Validators,
} from '@angular/forms';
import { Router } from '@angular/router';
import {
  BulkPermanentDeleteProductsCommand,
  DeletedProductDto,
  EmptyTrashCommand,
  ProductsClient,
  UserProfileDto,
  UsersClient,
} from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/services/confirm-dialog.helper';
import { ToastHelper } from '@core/services/toast.helper';
import { SessionStore } from '@core/state';
import { TableState } from '@core/ui';
import { TableStateDirective } from '@core/ui/table-state.directive';
import { DateRangeBinding } from '@core/utils/date-range-binding';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { TenantAutocompleteComponent } from '@shared/components/tenant-autocomplete/tenant-autocomplete';
import { UserAutocompleteComponent } from '@shared/components/user-autocomplete/user-autocomplete';
import { PrimeNGTagSeverity } from '@shared/types/primeng.types';
import { FilterPanel, PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DatePickerModule } from 'primeng/datepicker';
import { DrawerModule } from 'primeng/drawer';
import { FloatLabelModule } from 'primeng/floatlabel';
import { IconFieldModule } from 'primeng/iconfield';
import { InputIconModule } from 'primeng/inputicon';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { MultiSelectModule } from 'primeng/multiselect';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';
import { of } from 'rxjs';

@Component({
  selector: 'app-products-trash',
  imports: [
    CommonModule,
    ReactiveFormsModule,
    FormsModule,
    TableModule,
    ButtonModule,
    TagModule,
    DatePickerModule,
    MultiSelectModule,
    SelectModule,
    InputTextModule,
    IconFieldModule,
    InputIconModule,
    ConfirmDialogModule,
    ToastModule,
    FloatLabelModule,
    CardModule,
    MessageModule,
    FilterPanel,
    PageHeaderComponent,
    TableStateDirective,
    TooltipModule,
    TenantAutocompleteComponent,
    UserAutocompleteComponent,
    DrawerModule,
    ProductDetail,
  ],
  providers: [TableState],
  templateUrl: './product-trash.html',
})
export class ProductTrashComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(ProductsClient);
  private readonly usersClient = inject(UsersClient);
  private readonly messageHelper = inject(ToastHelper);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  private readonly router = inject(Router);
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupDataService);
  readonly trashTable = inject(TableState<DeletedProductDto>);
  protected readonly t = injectT();

  readonly filterForm = this.fb.group({
    productCode: [null as string | null, Validators.maxLength(20)],
    storeId: [null as number | null],
    tenantId: [null as number | null],
    createdAtRange: new FormControl<Date[] | null>(null),
    lastModifiedAtRange: new FormControl<Date[] | null>(null),
    createdByUserIds: new FormControl<number[] | null>(null),
    lastModifiedByUserIds: new FormControl<number[] | null>(null),
  });

  // Date range pickers — commit to form only when range is complete.
  readonly createdAt = new DateRangeBinding(this.filterForm.controls.createdAtRange);
  readonly lastModifiedAt = new DateRangeBinding(this.filterForm.controls.lastModifiedAtRange);

  private readonly selectedTenantId = toSignal(this.filterForm.controls.tenantId.valueChanges, {
    initialValue: null,
  });

  private readonly tenantUsersResource = rxResource<UserProfileDto[], number | null>({
    params: () => {
      if (this.sessionStore.isTenantAdmin()) return 0;
      return this.selectedTenantId();
    },
    stream: ({ params: tenantId }) => {
      if (tenantId === null) return of([]);
      return this.usersClient.getUsersByTenant(tenantId);
    },
  });

  readonly tenantUsers = computed<UserProfileDto[]>(() =>
    this.tenantUsersResource.hasValue() ? (this.tenantUsersResource.value() ?? []) : [],
  );

  readonly showUserMultiSelect = computed(
    () => this.sessionStore.isTenantAdmin() || this.selectedTenantId() !== null,
  );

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

  ngOnInit(): void {
    this.trashTable
      .withFilter(this.filterForm, { searchFieldName: 'productCode' })
      .connectSource((f, args) => {
        const created = DateRangeBinding.formatPair(f.createdAtRange);
        const lm = DateRangeBinding.formatPair(f.lastModifiedAtRange);

        return this.api.getDeletedProducts(
          f.productCode ?? undefined,
          f.storeId ?? undefined,
          f.tenantId ?? undefined,
          created?.after,
          created?.before,
          f.createdByUserIds ?? undefined,
          lm?.after,
          lm?.before,
          f.lastModifiedByUserIds ?? undefined,
          ...args,
        );
      });
  }

  openDetail(product: DeletedProductDto): void {
    this.selectedProductId.set(product.id);
    this.detailDrawerVisible.set(true);
  }

  backToProducts(): void {
    void this.router.navigate(['/products']);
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
    const command: EmptyTrashCommand = {
      storeId: this.filterForm.value.storeId ?? undefined,
      tenantId: this.filterForm.value.tenantId ?? undefined,
    };

    this.confirmationHelper.confirmDelete(() => this.api.emptyTrash(command), {
      message: this.t('productTrash.emptyTrashConfirm'),
      header: this.t('productTrash.emptyTrashHeader'),
      confirmPhrase: this.t('productTrash.emptyTrashConfirmPhrase'),
      onSuccess: () => this.trashTable.reload(),
    });
  }

  // ── User autocomplete bindings (SuperAdmin: single-user select when no tenant chosen) ───
  private readonly createdByUserIdsValue = toSignal(
    this.filterForm.controls.createdByUserIds.valueChanges,
    { initialValue: this.filterForm.controls.createdByUserIds.value },
  );

  readonly createdByAutocompleteValue = computed(() => this.createdByUserIdsValue()?.[0] ?? null);
  onCreatedByAutocompleteChange(userId: number | null): void {
    this.filterForm.controls.createdByUserIds.setValue(userId ? [userId] : null);
  }

  private readonly lastModifiedByUserIdsValue = toSignal(
    this.filterForm.controls.lastModifiedByUserIds.valueChanges,
    { initialValue: this.filterForm.controls.lastModifiedByUserIds.value },
  );

  readonly lastModifiedByAutocompleteValue = computed(
    () => this.lastModifiedByUserIdsValue()?.[0] ?? null,
  );
  onLastModifiedByAutocompleteChange(userId: number | null): void {
    this.filterForm.controls.lastModifiedByUserIds.setValue(userId ? [userId] : null);
  }

  private getRemainingDaysSeverity(remainingDays: number): PrimeNGTagSeverity {
    if (remainingDays > 15) return 'success';
    if (remainingDays > 7) return 'warn';
    return 'danger';
  }
}
