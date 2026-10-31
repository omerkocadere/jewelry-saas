import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, input, model, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { UserProfileDto } from '@core/api/models';
import { SubscriptionsService } from '@core/api/subscriptions/subscriptions.service';
import { UsersService } from '@core/api/users/users.service';
import { ImpersonationManager } from '@core/auth';
import { roleDisplayOf } from '@core/constants';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper } from '@core/ui';
import { AppDialog, EmptyState, PageHeader } from '@shared/ui';
import { NgxMaskPipe } from 'ngx-mask';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { SortableColumn, SortIcon, Table } from 'primeng/table';
import { Tag, TagSeverity } from 'primeng/tag';
import { ResetPasswordDialog } from './reset-password-dialog/reset-password-dialog';
import { UserFormDialog } from './user-form-dialog/user-form-dialog';

/** A user with the display values the table needs folded in. */
interface UserRow extends UserProfileDto {
  roleLabel: string;
  roleSeverity: TagSeverity;
  storeName: string | null;
  /**
   * The signed-in account's own row. The server refuses a reset of one's own password (it is changed
   * from the profile, with the current one) and a delete of oneself, so the row offers neither.
   */
  isSelf: boolean;
}

/**
 * The tenant's user list with its create / edit / reset-password / delete actions.
 *
 * Renders as a page under `/admin`, and as a dialog from the platform tenant list — where a
 * SuperAdmin passes the tenant to look at through `tenantId`.
 */
@Component({
  selector: 'app-user-management',
  imports: [
    AppDialog,
    NgTemplateOutlet,
    Table,
    SortableColumn,
    SortIcon,
    ButtonDirective,
    Tag,
    Card,
    NgxMaskPipe,
    EmptyState,
    PageHeader,
    UserFormDialog,
    ResetPasswordDialog,
  ],
  templateUrl: './user-management.html',
})
export class UserManagement {
  private readonly api = inject(UsersService);
  private readonly subscriptions = inject(SubscriptionsService);
  private readonly confirmation = inject(ConfirmDialogHelper);
  private readonly impersonation = inject(ImpersonationManager);
  private readonly lookup = inject(LookupData);
  protected readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  /** Which tenant to list. Dialog mode passes it; page mode reads the caller's own. */
  readonly tenantId = input<number>();
  readonly isModal = input(false);
  readonly visible = model(false);

  protected readonly formDialogVisible = signal(false);
  protected readonly resetPasswordDialogVisible = signal(false);
  protected readonly selectedUser = signal<UserProfileDto | null>(null);

  /**
   * `undefined` is the only thing that keeps a resource idle — a SuperAdmin who has not picked a
   * tenant yet has nothing to ask for. Everyone else reads their own tenant, which the endpoint
   * spells `0`. The role check belongs here rather than in `stream`, which runs untracked.
   */
  readonly #scope = computed(() => {
    const tenantId = this.tenantId();
    if (this.sessionStore.isSuperAdmin() && tenantId === undefined) return undefined;
    return tenantId ?? 0;
  });

  /**
   * True when `LookupData` already holds exactly this list. It preloads the caller's own tenant —
   * the one the endpoint spells `0` — for every store-managing role, so page mode was issuing a
   * second, byte-identical GET on open. Dialog mode asks for someone else's tenant, which nothing
   * has cached, and a SuperAdmin never triggers the preload in the first place.
   */
  readonly #useLookup = computed(() => this.#scope() === 0 && this.sessionStore.canManageStore());

  readonly #users = rxResource({
    params: () => (this.#useLookup() ? undefined : this.#scope()),
    stream: ({ params }) => this.api.getUsersByTenant(params),
  });

  readonly #usage = rxResource({
    params: this.#scope,
    stream: ({ params }) => this.subscriptions.getUsage(params),
  });

  protected readonly loading = computed(() =>
    this.#useLookup() ? this.lookup.usersLoading() : this.#users.isLoading(),
  );

  protected readonly usage = computed(() => (this.#usage.hasValue() ? this.#usage.value() : null));

  readonly #userList = computed<UserProfileDto[]>(() => {
    // Deleted accounts are dropped, not marked: the rows offer Edit, Delete and Reset password,
    // none of which mean anything for an account that is already gone. `LookupData` carries
    // them because the filter dropdowns need them; this is the one reader that does not.
    if (this.#useLookup()) return this.lookup.users().filter((u) => !u.isDeleted);
    return this.#users.hasValue() ? this.#users.value() : [];
  });

  protected readonly rows = computed<UserRow[]>(() => {
    const self = this.sessionStore.user()?.id;

    return this.#userList().map((user) => {
      const display = roleDisplayOf(user.roles);
      const store = user.storeId ? this.lookup.getStoreById(user.storeId) : undefined;

      return {
        ...user,
        roleLabel: this.t(display.labelKey),
        roleSeverity: display.severity,
        storeName: store?.name ?? null,
        isSelf: user.id === self,
      };
    });
  });

  protected reload(): void {
    // Refreshing the lookup rather than a local copy also un-stales every user dropdown elsewhere.
    if (this.#useLookup()) this.lookup.refreshUsers();
    else this.#users.reload();
    this.#usage.reload();
  }

  protected openCreateDialog(): void {
    this.selectedUser.set(null);
    this.formDialogVisible.set(true);
  }

  protected openEditDialog(user: UserProfileDto): void {
    this.selectedUser.set(user);
    this.formDialogVisible.set(true);
  }

  protected openResetPasswordDialog(user: UserProfileDto): void {
    this.selectedUser.set(user);
    this.resetPasswordDialogVisible.set(true);
  }

  protected deleteUser(user: UserProfileDto): void {
    this.confirmation.confirmDelete(() => this.api.deleteUser(String(user.id)), {
      message: this.t('users.confirmDelete', { name: user.fullName }),
      onSuccess: () => this.reload(),
    });
  }

  /**
   * Take over the session as this user (SuperAdmin only). `ImpersonationManager` does the cookie
   * swap, the profile refetch, the navigation and the toast; only the dialog is ours to close.
   */
  protected async loginAs(user: UserProfileDto): Promise<void> {
    if (await this.impersonation.impersonate(user)) this.visible.set(false);
  }
}
