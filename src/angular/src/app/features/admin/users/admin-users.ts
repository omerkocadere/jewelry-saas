import { CommonModule } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Client, UsageInfoDto, UserProfileDto } from '@core/api/api-client';
import { ConfirmationHelper } from '@core/services';
import { PrimeNGTagSeverity } from '@core/types/primeng.types';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ResetPasswordDialog } from './reset-password-dialog/reset-password-dialog';
import { UserFormDialog } from './user-form-dialog/user-form-dialog';

@Component({
  selector: 'app-admin-users',
  imports: [
    CommonModule,
    TableModule,
    ButtonModule,
    TagModule,
    PageHeaderComponent,
    UserFormDialog,
    ResetPasswordDialog,
    Card,
  ],
  templateUrl: './admin-users.html',
  styleUrls: ['./admin-users.css'],
})
export class AdminUsersComponent {
  private readonly apiClient = inject(Client);
  private readonly confirmationHelper = inject(ConfirmationHelper);

  formDialogVisible = signal(false);
  resetPasswordDialogVisible = signal(false);
  selectedUser = signal<UserProfileDto | null>(null);

  // Users resource - simple approach
  protected readonly usersResource = rxResource<UserProfileDto[], void>({
    stream: () => this.apiClient.getUsersByTenant(0),
  });

  readonly users = computed(() => this.usersResource.value() ?? []);
  readonly loading = computed(() => this.usersResource.isLoading());

  // Enrich users with role display data
  readonly enrichedUsers = computed(() =>
    this.users().map((user) => ({
      ...user,
      roleLabel: this.getRoleLabel(user.roles),
      roleSeverity: this.getRoleSeverity(user.roles),
    }))
  );

  // Usage resource
  protected readonly usageResource = rxResource<UsageInfoDto, void>({
    stream: () => this.apiClient.getSubscriptionUsage(),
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
