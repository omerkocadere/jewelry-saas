import { CommonModule } from '@angular/common';
import { Component, computed, inject, input, model, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Client, UserProfileDto } from '@core/api/api-client';
import { ConfirmationHelper } from '@core/services';
import { SessionStore } from '@core/state';
import { PrimeNGTagSeverity } from '@core/types/primeng.types';
import { DialogHeaderComponent, PageHeaderComponent } from '@shared/ui';
import { NgxMaskPipe } from 'ngx-mask';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { DialogModule } from 'primeng/dialog';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { of } from 'rxjs';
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
    NgxMaskPipe,
    PageHeaderComponent,
    UserFormDialog,
    ResetPasswordDialog,
    Card,
    DialogHeaderComponent,
  ],
  templateUrl: './user-management.html',
  styleUrls: ['./user-management.css'],
})
export class UserManagement {
  private readonly apiClient = inject(Client);
  private readonly confirmationHelper = inject(ConfirmationHelper);
  readonly sessionStore = inject(SessionStore);

  // Inputs
  tenantId = input<number>(0); // Required for modal mode, auto-derived for page mode
  isModal = input<boolean>(false);
  visible = model<boolean>(false);

  // Dialog state
  formDialogVisible = signal(false);
  resetPasswordDialogVisible = signal(false);
  selectedUser = signal<UserProfileDto | null>(null);

  // Users resource
  protected readonly usersResource = rxResource({
    params: () => ({
      isModal: this.isModal(),
      visible: this.visible(),
      tenantId: this.tenantId(),
      isSuperAdmin: this.sessionStore.isSuperAdmin(),
    }),
    stream: ({ params }) => {
      // For modal mode, only fetch when visible
      if (params.isModal && !params.visible) {
        return of([]);
      }

      if (params.isSuperAdmin) {
        return this.apiClient.getUsersByTenant(params.tenantId);
      }

      return this.apiClient.getUsersByTenant(0);
    },
  });

  readonly users = computed(() => this.usersResource.value() ?? []);
  readonly loading = computed(() => this.usersResource.isLoading());

  // Enrich users with role display data
  readonly enrichedUsers = computed(() =>
    this.users().map((user) => ({
      ...user,
      roleLabel: this.getRoleLabel(user.roles),
      roleSeverity: this.getRoleSeverity(user.roles),
    })),
  );

  // Usage resource
  protected readonly usageResource = rxResource({
    params: () => ({
      isModal: this.isModal(),
      visible: this.visible(),
      tenantId: this.tenantId(),
      isSuperAdmin: this.sessionStore.isSuperAdmin(),
    }),
    stream: ({ params }) => {
      // For modal mode, only fetch when visible
      if (params.isModal && !params.visible) {
        return of(null);
      }

      // SuperAdmin: fetch usage for specified tenant
      if (params.isSuperAdmin) {
        return this.apiClient.getSubscriptionUsage(params.tenantId);
      }

      // TenantAdmin: fetch own tenant's usage (backend ignores tenantId for TenantAdmin)
      return this.apiClient.getSubscriptionUsage(0);
    },
  });

  readonly usage = computed(() => this.usageResource.value());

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
      message: `${user.firstName} ${user.lastName} kullanıcısını silmek istediğinize emin misiniz?`,
      onSuccess: () => {
        this.usersResource.reload();
        this.usageResource.reload();
      },
    });
  }

  getRoleSeverity(roles: string[]): PrimeNGTagSeverity {
    if (roles.includes('TenantAdmin')) return 'warn';
    if (roles.includes('TenantStaff')) return 'success';
    return 'secondary';
  }

  getRoleLabel(roles: string[]): string {
    if (roles.includes('TenantAdmin')) return 'Yönetici';
    if (roles.includes('TenantStaff')) return 'Kullanıcı';
    return 'Bilinmeyen';
  }
}
