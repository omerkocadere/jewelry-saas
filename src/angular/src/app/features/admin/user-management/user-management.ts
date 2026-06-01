import { CommonModule } from '@angular/common';
import { Component, computed, inject, input, model, signal } from '@angular/core';
import { rxResource, takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { SubscriptionsClient, UserProfileDto, UsersClient } from '@core/api/api-client';
import { ImpersonationManager } from '@core/auth';
import { AppRoles } from '@core/constants';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { PrimeNGTagSeverity } from '@shared/types/primeng.types';
import { DialogHeader, PageHeader } from '@shared/ui';
import { NgxMaskPipe } from 'ngx-mask';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { DialogModule } from 'primeng/dialog';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { filter, of } from 'rxjs';
import { ResetPasswordDialog } from './reset-password-dialog/reset-password-dialog';
import { UserFormDialog } from './user-form-dialog/user-form-dialog';

/**
 * User management component - displays user list with CRUD operations
 * Can be used standalone as page or wrapped in p-dialog for modal mode
 * Pattern: Similar to product-detail (isModal input controls behavior)
 *
 * Features:
 * - Create, Edit, Delete, Reset Password for users
 * - Usage limit tracking
 * - Role-based display
 */
@Component({
  selector: 'app-user-management',
  imports: [
    CommonModule,
    TableModule,
    ButtonModule,
    TagModule,
    DialogModule,
    TooltipModule,
    NgxMaskPipe,
    PageHeader,
    UserFormDialog,
    ResetPasswordDialog,
    Card,
    DialogHeader,
  ],
  templateUrl: './user-management.html',
  styleUrls: ['./user-management.css'],
})
export class UserManagement {
  private readonly apiClient = inject(UsersClient);
  private readonly subscriptionsClient = inject(SubscriptionsClient);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  private readonly messageHelper = inject(ToastHelper);
  private readonly impersonationService = inject(ImpersonationManager);
  private readonly lookupData = inject(LookupData);
  readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  // Inputs
  tenantId = input<number | undefined>(undefined); // Required for modal mode, auto-derived for page mode
  isModal = input<boolean>(false);
  visible = model<boolean>(false);

  // Dialog state
  formDialogVisible = signal(false);
  resetPasswordDialogVisible = signal(false);
  selectedUser = signal<UserProfileDto | null>(null);

  // Users resource
  protected readonly usersResource = rxResource({
    params: () => [this.tenantId()],
    stream: () => {
      const tenantId = this.tenantId();

      // Don't fetch if tenantId is undefined (modal not opened yet or no tenant selected)
      if (this.sessionStore.isSuperAdmin() && tenantId == undefined) {
        return of([]);
      }

      // Use tenantId (or 0 for current user's tenant)
      return this.apiClient.getUsersByTenant(tenantId ?? 0);
    },
  });

  readonly users = computed(() =>
    this.usersResource.hasValue() ? this.usersResource.value() : [],
  );

  readonly loading = computed(() => this.usersResource.isLoading());

  // Enrich users with role display data
  readonly enrichedUsers = computed(() =>
    this.users().map((user) => ({
      ...user,
      roleLabel: this.getRoleLabel(user.roles),
      roleSeverity: this.getRoleSeverity(user.roles),
      storeName: user.storeId
        ? (this.lookupData.getStoreById(user.storeId)?.name ?? '—')
        : null,
    })),
  );

  // Usage resource
  protected readonly usageResource = rxResource({
    params: () => [this.tenantId()],
    stream: () => {
      const tenantId = this.tenantId();

      // Don't fetch if tenantId is undefined (modal not opened yet or no tenant selected)
      if (this.sessionStore.isSuperAdmin() && tenantId == undefined) {
        return of(null);
      }

      // Use tenantId (or 0 for current user's tenant)
      return this.subscriptionsClient.getUsage(tenantId ?? 0);
    },
  });

  readonly usage = computed(() => {
    return this.usageResource.hasValue() ? this.usageResource.value() : undefined;
  });

  constructor() {
    // Reset selected user when dialog closes so re-opening the same user
    // triggers a new signal emission (null → user) bypassing distinctUntilChanged.
    toObservable(this.formDialogVisible)
      .pipe(filter((v) => !v), takeUntilDestroyed())
      .subscribe(() => this.selectedUser.set(null));
  }

  openCreateDialog() {
    this.selectedUser.set(null);
    this.formDialogVisible.set(true);
  }

  openEditDialog(user: UserProfileDto) {
    this.selectedUser.set(user);
    this.formDialogVisible.set(true);
  }

  openResetPasswordDialog(user: UserProfileDto) {
    this.selectedUser.set(user);
    this.resetPasswordDialogVisible.set(true);
  }

  deleteUser(user: UserProfileDto) {
    this.confirmationHelper.confirmDelete(() => this.apiClient.deleteUser(user.id.toString()), {
      message: this.t('users.confirmDelete', { name: `${user.firstName} ${user.lastName}` }),
      onSuccess: () => {
        this.usersResource.reload();
        this.usageResource.reload();
      },
    });
  }

  getRoleSeverity(roles: string[]): PrimeNGTagSeverity {
    if (roles.includes(AppRoles.TenantAdmin)) return 'warn';
    if (roles.includes(AppRoles.StockOfficer)) return 'success';
    if (roles.includes(AppRoles.StoreStaff)) return 'info';
    return 'secondary';
  }

  getRoleLabel(roles: string[]): string {
    if (roles.includes(AppRoles.TenantAdmin)) return this.t('users.roleAdmin');
    if (roles.includes(AppRoles.StockOfficer)) return this.t('users.roleStockOfficer');
    if (roles.includes(AppRoles.StoreStaff)) return this.t('users.roleStoreStaff');
    return this.t('users.roleUnknown');
  }

  /**
   * Login as the specified user (SuperAdmin only)
   * Closes the modal and navigates to home as the impersonated user
   */
  loginAs(user: UserProfileDto) {
    this.impersonationService.impersonate(user.id).subscribe({
      next: () => {
        // Close the dialog if in modal mode
        this.visible.set(false);
        this.messageHelper.success(
          this.t('users.loginAsSuccess', { name: `${user.firstName} ${user.lastName}` }),
        );
      },
      error: (err) => {
        console.error('Impersonation failed:', err);
        this.messageHelper.error(this.t('users.loginAsFailed'));
      },
    });
  }
}
