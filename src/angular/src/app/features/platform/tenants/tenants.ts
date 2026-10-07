import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import type {
  GetAllTenantsParams,
  SubscriptionStatus,
  TenantDto,
  TenantSearchDto,
} from '@core/api/models';
import { SubscriptionPlansService } from '@core/api/subscription-plans/subscription-plans.service';
import { TenantsService } from '@core/api/tenants/tenants.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, TableState } from '@core/ui';
import { TableStateDirective } from '@core/ui/table-state.directive';
import { valueOr } from '@core/utils/resource-value';
import { SubscriptionView } from '@features/admin/subscription/subscription-view/subscription-view';
import {
  getDaysUntilExpiryDisplay,
  getPlanDisplay,
  getSubscriptionStatusDisplay,
} from '@features/admin/subscription/subscription.utils';
import { UserManagement } from '@features/admin/user-management/user-management';
import { SIGNAL_FORM } from '@shared/forms';
import { EmptyState, FilterPanel, PageHeader } from '@shared/ui';
import { NgxMaskPipe } from 'ngx-mask';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tab, TabList, Tabs } from 'primeng/tabs';
import { TagModule } from 'primeng/tag';
import { Tooltip } from 'primeng/tooltip';
import { CreateTenantDialog } from './create-tenant-dialog/create-tenant-dialog';
import { TenantFormDialog } from './tenant-form-dialog/tenant-form-dialog';
import { TenantInvoicing } from './tenant-invoicing/tenant-invoicing';

type TenantsTab = 'list' | 'invoicing';

@Component({
  selector: 'app-tenants',
  imports: [
    DatePipe,
    SIGNAL_FORM,
    ButtonDirective,
    TableModule,
    TagModule,
    InputTextModule,
    FloatLabelModule,
    SelectModule,
    Tooltip,
    NgxMaskPipe,
    EmptyState,
    PageHeader,
    CreateTenantDialog,
    TenantFormDialog,
    TableStateDirective,
    UserManagement,
    SubscriptionView,
    Card,
    FilterPanel,
    Tab,
    TabList,
    Tabs,
    TenantInvoicing,
  ],
  providers: [TableState],
  templateUrl: './tenants.html',
})
export class Tenants {
  private readonly api = inject(TenantsService);
  private readonly plansClient = inject(SubscriptionPlansService);
  private readonly confirmation = inject(ConfirmDialogHelper);
  readonly tenantsTable = inject(TableState<TenantDto>);
  protected readonly t = injectT();

  // A factory, not a constant: `clear` hands the result straight to the model, so a shared object
  // would let one screen's cleared values alias the next one's.
  private static defaults() {
    return {
      searchTerm: '',
      subscriptionPlanId: null as number | null,
      subscriptionStatus: null as SubscriptionStatus | null,
    };
  }

  /** The model *is* the criteria — `connectSource` takes a plain Signal, so no bridge is needed. */
  private readonly criteria = signal(Tenants.defaults());
  protected readonly filterForm = form(this.criteria);

  // Plan options loaded dynamically (plans are DB entities, not enums anymore)
  // activeOnly=true: backend filters inactive plans — no client-side filtering needed
  private readonly plansResource = rxResource({
    stream: () => this.plansClient.getAll({ activeOnly: true }),
  });

  private readonly plans = valueOr(this.plansResource, []);

  readonly planOptions = computed(() =>
    this.plans().map((plan) => ({
      label: plan.name,
      value: plan.id,
    })),
  );

  readonly statusOptions = computed(() =>
    (
      [
        'Active',
        'Overdue',
        'Suspended',
        'Inactive',
      ] as const satisfies readonly SubscriptionStatus[]
    ).map((status) => ({
      label: getSubscriptionStatusDisplay(this.t, status).label,
      value: status,
    })),
  );

  /**
   * The page's two tabs: the tenants, and a tenant's invoicing — its mode and PayFlex account, which only the
   * platform sets. Rendered one at a time, so the invoicing tab asks nothing until it is opened.
   */
  protected readonly activeTab = signal<TenantsTab>('list');

  /** The tenant the invoicing tab shows — picked there, or handed over by a row's action. */
  protected readonly invoicingTenant = signal<TenantSearchDto | null>(null);

  // Dialog state
  createDialogVisible = signal(false);
  editDialogVisible = signal(false);
  tenantUsersDialogVisible = signal(false);
  subscriptionDialogVisible = signal(false);
  selectedTenant = signal<TenantDto | null>(null);

  // Enriched tenant rows for the table
  readonly enrichedTenants = computed(() =>
    this.tenantsTable.items().map((tenant) => ({
      ...tenant,
      planDisplay: getPlanDisplay(this.t, tenant.subscription?.plan),
      statusDisplay: getSubscriptionStatusDisplay(this.t, tenant.subscription?.status),
      daysDisplay: getDaysUntilExpiryDisplay(this.t, tenant.subscription?.daysRemaining),
    })),
  );

  constructor() {
    this.tenantsTable.connectSource({
      criteria: this.criteria,
      clear: () => this.criteria.set(Tenants.defaults()),
      // The backend rejects a search term under 3 characters, so don't send one.
      minLength: 3,
      params: (f, page): GetAllTenantsParams => ({
        ...page,
        SearchTerm: f.searchTerm,
        SubscriptionPlanId: f.subscriptionPlanId,
        SubscriptionStatus: f.subscriptionStatus,
      }),
      fetch: (params) => this.api.getAllTenants(params),
    });
  }

  openCreateDialog(): void {
    this.createDialogVisible.set(true);
  }

  openEditDialog(tenant: TenantDto): void {
    this.selectedTenant.set(tenant);
    this.editDialogVisible.set(true);
  }

  openTenantUsersDialog(tenant: TenantDto): void {
    this.selectedTenant.set(tenant);
    this.tenantUsersDialogVisible.set(true);
  }

  openSubscriptionDialog(tenant: TenantDto): void {
    this.selectedTenant.set(tenant);
    this.subscriptionDialogVisible.set(true);
  }

  protected selectTab(tab: string | number | undefined): void {
    if (tab === 'list' || tab === 'invoicing') this.activeTab.set(tab);
  }

  openInvoicing(tenant: TenantDto): void {
    this.invoicingTenant.set({ id: tenant.id, name: tenant.name });
    this.activeTab.set('invoicing');
  }

  deleteTenant(tenant: TenantDto): void {
    this.confirmation.confirmDelete(() => this.api.deleteTenant(tenant.id), {
      header: this.t('tenantList.deleteHeader'),
      message: this.t('tenantList.deleteConfirm', { name: tenant.name }),
      onSuccess: () => this.tenantsTable.reload(),
    });
  }
}
