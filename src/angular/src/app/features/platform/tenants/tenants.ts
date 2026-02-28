import { DatePipe } from '@angular/common';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import {
  TenantsClient,
  SubscriptionPlan,
  SubscriptionStatus,
  TenantDto,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/services';
import { TableState } from '@core/ui';
import { TableStateDirective } from '@core/ui/table-state.directive';
import { UserManagement } from '@features/admin/user-management/user-management';
import { SubscriptionView } from '@features/admin/subscription/subscription-view/subscription-view';
import {
  getDaysUntilExpiryDisplay,
  getSubscriptionPlanDisplay,
  getSubscriptionStatusDisplay,
} from '@features/admin/subscription/subscription.utils';
import { PageHeaderComponent } from '@shared/ui';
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
  ],
  providers: [TableState],
  templateUrl: './tenants.html',
})
export class Tenants implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(TenantsClient);
  private readonly confirmation = inject(ConfirmDialogHelper);
  readonly tenantsTable = inject(TableState<TenantDto>);
  protected readonly t = injectT();

  readonly filterForm = this.fb.group({
    searchTerm: [null],
    subscriptionPlan: [null],
    subscriptionStatus: [null],
  });

  // Filter options - Type-safe, local definitions
  readonly planOptions = computed(() =>
    (
      ['Basic', 'Pro', 'Enterprise'] as const satisfies readonly SubscriptionPlan[]
    ).map((plan) => ({
      label: getSubscriptionPlanDisplay(this.t, plan).label,
      value: plan,
    })),
  );

  readonly statusOptions = computed(() =>
    (
      ['Active', 'Overdue', 'Suspended', 'Inactive'] as const satisfies readonly SubscriptionStatus[]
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

  // ==================== COMPUTED DISPLAY DATA (Modern Pattern - No Middleman) ====================
  // Single computed signal that enriches tenant data with display properties
  // Avoids multiple function calls in template, memoized for performance
  readonly enrichedTenants = computed(() =>
    this.tenantsTable.items().map((tenant) => ({
      ...tenant,
      planDisplay: getSubscriptionPlanDisplay(this.t, tenant.subscription?.plan),
      statusDisplay: getSubscriptionStatusDisplay(this.t, tenant.subscription?.status),
      daysDisplay: getDaysUntilExpiryDisplay(this.t, tenant.subscription?.daysRemaining),
    })),
  );

  ngOnInit(): void {
    this.tenantsTable.withFilter(this.filterForm).connectSource((f, args) => {
      return this.api.getAllTenants(f.subscriptionPlan, f.subscriptionStatus, ...args);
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
      header: 'Kiracıyı Sil',
      message: `"${tenant.name}" kiracısını silmek istediğinizden emin misiniz? Bu işlem geri alınamaz ve tüm ilgili veriler (mağazalar, kullanıcılar, ürünler) silinecektir.`,
      onSuccess: () => this.tenantsTable.reload(),
    });
  }
}
