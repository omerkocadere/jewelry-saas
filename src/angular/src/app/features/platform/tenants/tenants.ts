import { DatePipe } from '@angular/common';
import { Component, computed, ElementRef, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import type { GetAllTenantsParams, SubscriptionStatus, TenantDto } from '@core/api/models';
import { SubscriptionPlansService } from '@core/api/subscription-plans/subscription-plans.service';
import { TenantsService } from '@core/api/tenants/tenants.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, TableState, ViewportFit } from '@core/ui';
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
import { TagModule } from 'primeng/tag';
import { Tooltip } from 'primeng/tooltip';
import { CreateTenantDialog } from './create-tenant-dialog/create-tenant-dialog';
import { TenantFormDialog } from './tenant-form-dialog/tenant-form-dialog';
import { TenantInvoicingDialog } from './tenant-invoicing/tenant-invoicing-dialog';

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
    TenantInvoicingDialog,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './tenants.html',
  host: { class: 'block' },
})
export class Tenants {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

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

  // Dialog state
  createDialogVisible = signal(false);
  editDialogVisible = signal(false);
  tenantUsersDialogVisible = signal(false);
  subscriptionDialogVisible = signal(false);
  /** A tenant's invoicing — its mode and PayFlex account, which only the platform sets. */
  protected readonly invoicingDialogVisible = signal(false);
  /** The tenant the invoicing dialog is mounted for: kept until the dialog has closed, so it reads afresh each time. */
  protected readonly invoicingTenant = signal<TenantDto | null>(null);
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

  openInvoicing(tenant: TenantDto): void {
    this.invoicingTenant.set(tenant);
    this.invoicingDialogVisible.set(true);
  }

  /** Let go of the tenant once the panel is out — unless the row was tapped again while it was leaving. */
  protected invoicingClosed(): void {
    if (!this.invoicingDialogVisible()) this.invoicingTenant.set(null);
  }

  /** MASAK on or off for one tenant. Off only at the tenant's written request: the law's duties stay theirs. */
  protected toggleCompliance(tenant: TenantDto): void {
    const enabled = !tenant.complianceEnabled;
    const key = enabled ? 'complianceOn' : 'complianceOff';
    this.confirmation.confirmAction(
      () => this.api.setTenantCompliance(tenant.id, { tenantId: tenant.id, enabled }),
      {
        header: this.t(`tenantList.${key}Header`),
        message: this.t(`tenantList.${key}Confirm`, { name: tenant.name }),
        successMessage: this.t(`tenantList.${key}Success`),
        severity: enabled ? 'info' : 'warn',
        acceptLabel: this.t(`tenantList.${key}Action`),
        acceptSeverity: enabled ? 'primary' : 'warn',
        onSuccess: () => this.tenantsTable.refresh(),
      },
    );
  }

  deleteTenant(tenant: TenantDto): void {
    this.confirmation.confirmDelete(() => this.api.deleteTenant(tenant.id), {
      header: this.t('tenantList.deleteHeader'),
      message: this.t('tenantList.deleteConfirm', { name: tenant.name }),
      onSuccess: () => this.tenantsTable.reload(),
    });
  }
}
