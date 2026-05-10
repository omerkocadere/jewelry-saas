import { DatePipe } from '@angular/common';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import {
  SubscriptionPlansClient,
  SubscriptionStatus,
  TenantDto,
  TenantsClient,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, ToastHelper } from '@core/services';
import { TableState } from '@core/ui';
import { TableStateDirective } from '@core/ui/table-state.directive';
import { SubscriptionView } from '@features/admin/subscription/subscription-view/subscription-view';
import {
  getDaysUntilExpiryDisplay,
  getPlanDisplay,
  getSubscriptionStatusDisplay,
} from '@features/admin/subscription/subscription.utils';
import { UserManagement } from '@features/admin/user-management/user-management';
import { FilterPanel, PageHeaderComponent } from '@shared/ui';
import { NgxMaskPipe } from 'ngx-mask';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { TenantFormDialog } from './tenant-form-dialog/tenant-form-dialog';

@Component({
  selector: 'app-tenants',
  imports: [
    DatePipe,
    ReactiveFormsModule,
    ButtonModule,
    TableModule,
    TagModule,
    InputTextModule,
    FloatLabelModule,
    SelectModule,
    TooltipModule,
    NgxMaskPipe,
    PageHeaderComponent,
    TenantFormDialog,
    TableStateDirective,
    UserManagement,
    SubscriptionView,
    Card,
    DialogModule,
    FilterPanel,
  ],
  providers: [TableState],
  templateUrl: './tenants.html',
})
export class Tenants implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(TenantsClient);
  private readonly plansClient = inject(SubscriptionPlansClient);
  private readonly confirmation = inject(ConfirmDialogHelper);
  private readonly toast = inject(ToastHelper);
  readonly tenantsTable = inject(TableState<TenantDto>);
  protected readonly t = injectT();

  readonly filterForm = this.fb.group({
    searchTerm: [null],
    subscriptionPlanId: [null as number | null],
    subscriptionStatus: [null],
  });

  // Plan options loaded dynamically (plans are DB entities, not enums anymore)
  // activeOnly=true: backend filters inactive plans — no client-side filtering needed
  private readonly plansResource = rxResource({
    stream: () => this.plansClient.getAll(true),
  });

  readonly planOptions = computed(() =>
    (this.plansResource.hasValue() ? (this.plansResource.value() ?? []) : []).map((plan) => ({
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

  ngOnInit(): void {
    this.tenantsTable.withFilter(this.filterForm).connectSource((f, args) => {
      return this.api.getAllTenants(
        f.subscriptionPlanId ?? undefined,
        f.subscriptionStatus ?? undefined,
        ...args,
      );
    });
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

  onTenantSaved(): void {
    this.editDialogVisible.set(false);
    this.tenantsTable.reload();
  }

  deleteTenant(tenant: TenantDto): void {
    this.confirmation.confirmDelete(() => this.api.deleteTenant(tenant.id), {
      header: this.t('tenantList.deleteHeader'),
      message: this.t('tenantList.deleteConfirm', { name: tenant.name }),
      onSuccess: () => this.tenantsTable.reload(),
    });
  }

  toggleVip(tenant: TenantDto): void {
    const newIsVip = !tenant.isVip;
    this.api.setTenantVip(tenant.id, { tenantId: tenant.id, isVip: newIsVip }).subscribe({
      next: () => {
        tenant.isVip = newIsVip;
        this.toast.success(
          this.t(newIsVip ? 'tenantList.vipSetSuccess' : 'tenantList.vipRemovedSuccess'),
        );
      },
    });
  }
}
