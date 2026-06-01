import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { UserProfileDto, UsersClient } from '@core/api/api-client';
import { ImpersonationManager } from '@core/auth';
import { AppRoles } from '@core/constants';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, TableState, ToastHelper } from '@core/ui';
import { TableStateDirective } from '@core/ui/table-state.directive';
import { ResetPasswordDialog } from '@features/admin/user-management/reset-password-dialog/reset-password-dialog';
import { UserFormDialog } from '@features/admin/user-management/user-form-dialog/user-form-dialog';
import { PrimeNGTagSeverity } from '@shared/types/primeng.types';
import { FilterPanel, PageHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { SuperAdminFormDialog } from './super-admin-form-dialog/super-admin-form-dialog';

type EnrichedUser = UserProfileDto & {
  roleLabel: string;
  roleSeverity: PrimeNGTagSeverity;
  isSuperAdmin: boolean;
};

@Component({
  selector: 'app-platform-user-management',
  imports: [
    ReactiveFormsModule,
    TableModule,
    ButtonModule,
    TagModule,
    TooltipModule,
    InputTextModule,
    FloatLabelModule,
    SelectModule,
    MessageModule,
    PageHeader,
    UserFormDialog,
    ResetPasswordDialog,
    SuperAdminFormDialog,
    TableStateDirective,
    Card,
    FilterPanel,
  ],
  providers: [TableState],
  templateUrl: './platform-user-management.html',
})
export class PlatformUserManagement implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly usersClient = inject(UsersClient);
  private readonly impersonationService = inject(ImpersonationManager);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  private readonly messageHelper = inject(ToastHelper);
  protected readonly t = injectT();

  readonly usersTable = inject(TableState<UserProfileDto>);

  readonly filterForm = this.fb.group({
    firstName: [null as string | null],
    lastName: [null as string | null],
    email: [null as string | null],
    tenantName: [null as string | null],
    role: [null as string | null],
  });

  // Dialog state
  readonly superAdminDialogVisible = signal(false);
  readonly formDialogVisible = signal(false);
  readonly resetPasswordDialogVisible = signal(false);
  readonly selectedUser = signal<UserProfileDto | null>(null);

  readonly roleFilterOptions = computed(() => [
    { label: this.t('platformUsers.roleSuperAdmin'), value: AppRoles.SuperAdmin },
    { label: this.t('platformUsers.roleAdmin'), value: AppRoles.TenantAdmin },
    { label: this.t('platformUsers.roleStoreStaff'), value: AppRoles.StoreStaff },
    { label: this.t('platformUsers.roleStockOfficer'), value: AppRoles.StockOfficer },
  ]);

  readonly enrichedUsers = computed<EnrichedUser[]>(() =>
    this.usersTable.items().map((user) => {
      const roles = user.roles ?? [];
      return {
        ...user,
        roleLabel: this.getRoleLabel(roles),
        roleSeverity: this.getRoleSeverity(roles),
        isSuperAdmin: roles.includes(AppRoles.SuperAdmin),
      };
    }),
  );

  ngOnInit(): void {
    this.usersTable.withFilter(this.filterForm, { minLength: 2 }).connectSource((f, args) => {
      return this.usersClient.getAllUsers(
        f.firstName,
        f.lastName,
        f.email,
        f.tenantName,
        f.role,
        ...args,
      );
    });
  }

  openCreateSuperAdminDialog(): void {
    this.superAdminDialogVisible.set(true);
  }

  openEditDialog(user: UserProfileDto): void {
    this.selectedUser.set(user);
    this.formDialogVisible.set(true);
  }

  openResetPasswordDialog(user: UserProfileDto): void {
    this.selectedUser.set(user);
    this.resetPasswordDialogVisible.set(true);
  }

  deleteUser(user: UserProfileDto): void {
    this.confirmationHelper.confirmDelete(() => this.usersClient.deleteUser(user.id.toString()), {
      message: this.t('platformUsers.confirmDelete', {
        name: `${user.firstName} ${user.lastName}`,
      }),
      onSuccess: () => {
        this.usersTable.reload();
      },
    });
  }

  loginAs(user: UserProfileDto): void {
    this.impersonationService.impersonate(user.id).subscribe({
      next: () => {
        this.messageHelper.success(
          this.t('users.loginAsSuccess', { name: `${user.firstName} ${user.lastName}` }),
        );
      },
      error: () => {
        this.messageHelper.error(this.t('users.loginAsFailed'));
      },
    });
  }

  private getRoleSeverity(roles: string[]): PrimeNGTagSeverity {
    if (roles.includes(AppRoles.SuperAdmin)) return 'danger';
    if (roles.includes(AppRoles.TenantAdmin)) return 'warn';
    if (roles.includes(AppRoles.StockOfficer)) return 'success';
    if (roles.includes(AppRoles.StoreStaff)) return 'info';
    return 'secondary';
  }

  private getRoleLabel(roles: string[]): string {
    if (roles.includes(AppRoles.SuperAdmin)) return this.t('platformUsers.roleSuperAdmin');
    if (roles.includes(AppRoles.TenantAdmin)) return this.t('platformUsers.roleAdmin');
    if (roles.includes(AppRoles.StockOfficer)) return this.t('platformUsers.roleStockOfficer');
    if (roles.includes(AppRoles.StoreStaff)) return this.t('platformUsers.roleStoreStaff');
    return roles[0] ?? '—';
  }
}
