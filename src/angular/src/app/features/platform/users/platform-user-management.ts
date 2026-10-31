import { Component, computed, ElementRef, inject, signal } from '@angular/core';
import { form } from '@angular/forms/signals';
import type { GetAllUsersParams, UserProfileDto } from '@core/api/models';
import { UsersService } from '@core/api/users/users.service';
import { ImpersonationManager } from '@core/auth';
import { AppRoles, ROLE_DISPLAY, roleDisplayOf } from '@core/constants';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, TableState, TableStateDirective, ViewportFit } from '@core/ui';
import { ResetPasswordDialog } from '@features/admin/user-management/reset-password-dialog/reset-password-dialog';
import { UserFormDialog } from '@features/admin/user-management/user-form-dialog/user-form-dialog';
import { SIGNAL_FORM } from '@shared/forms';
import { EmptyState, FilterPanel, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule, TagSeverity } from 'primeng/tag';
import { Tooltip } from 'primeng/tooltip';
import { SuperAdminFormDialog } from './super-admin-form-dialog/super-admin-form-dialog';

type EnrichedUser = UserProfileDto & {
  roleLabel: string;
  roleSeverity: TagSeverity;
  isSuperAdmin: boolean;
  /** The signed-in SuperAdmin's own row: the server refuses a reset of one's own password there. */
  isSelf: boolean;
};

@Component({
  selector: 'app-platform-user-management',
  imports: [
    SIGNAL_FORM,
    TableModule,
    ButtonDirective,
    TagModule,
    Tooltip,
    InputTextModule,
    FloatLabelModule,
    SelectModule,
    EmptyState,
    PageHeader,
    UserFormDialog,
    ResetPasswordDialog,
    SuperAdminFormDialog,
    TableStateDirective,
    Card,
    FilterPanel,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './platform-user-management.html',
  host: { class: 'block' },
})
export class PlatformUserManagement {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  private readonly usersClient = inject(UsersService);
  private readonly impersonationService = inject(ImpersonationManager);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  private readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  readonly usersTable = inject(TableState<UserProfileDto>);

  // A factory, not a constant: `clear` hands the result straight to the model, so a shared object
  // would let one screen's cleared values alias the next one's.
  private static defaults() {
    return {
      firstName: '',
      lastName: '',
      email: '',
      tenantName: '',
      role: null as string | null,
    };
  }

  /** The model *is* the criteria — `connectSource` takes a plain Signal, so no bridge is needed. */
  private readonly criteria = signal(PlatformUserManagement.defaults());
  protected readonly filterForm = form(this.criteria);

  // Dialog state
  readonly superAdminDialogVisible = signal(false);
  readonly formDialogVisible = signal(false);
  readonly resetPasswordDialogVisible = signal(false);
  readonly selectedUser = signal<UserProfileDto | null>(null);

  /** The filter's options are the display table itself — same roles, same labels, same order. */
  readonly roleFilterOptions = computed(() =>
    ROLE_DISPLAY.map((entry) => ({ label: this.t(entry.labelKey), value: entry.role })),
  );

  readonly enrichedUsers = computed<EnrichedUser[]>(() => {
    const self = this.sessionStore.user()?.id;

    return this.usersTable.items().map((user) => {
      const roles = user.roles ?? [];
      const display = roleDisplayOf(roles);
      return {
        ...user,
        roleLabel: this.t(display.labelKey),
        roleSeverity: display.severity,
        isSuperAdmin: roles.includes(AppRoles.SuperAdmin),
        isSelf: user.id === self,
      };
    });
  });

  constructor() {
    this.usersTable.connectSource({
      criteria: this.criteria,
      clear: () => this.criteria.set(PlatformUserManagement.defaults()),
      minLength: 2,
      params: (f, page): GetAllUsersParams => ({
        ...page,
        FirstName: f.firstName,
        LastName: f.lastName,
        Email: f.email,
        TenantName: f.tenantName,
        Role: f.role,
      }),
      fetch: (params) => this.usersClient.getAllUsers(params),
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

  /** `ImpersonationManager` reports the outcome; this screen has no dialog to close after it. */
  loginAs(user: UserProfileDto): void {
    void this.impersonationService.impersonate(user);
  }
}
