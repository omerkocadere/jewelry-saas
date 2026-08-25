import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import type { BankAccountDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ConfirmDialogHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { BankAccountFormDialog } from './bank-account-form-dialog/bank-account-form-dialog';

/**
 * The shop's bank accounts — where a havale lands.
 *
 * <p>Not a `TableState`: a shop has a handful of accounts, not a paged list, and a table with a
 * paginator under four rows is furniture. Cards at every width for the same reason the drawer and
 * fiş screens use them — this is read on a phone.</p>
 *
 * <p>Its own resource rather than `LookupData`: the POS tender dialog is the only other reader and
 * it fetches on open, so a second cached owner would buy nothing and could go stale behind this
 * screen's own edits.</p>
 */
@Component({
  selector: 'app-bank-accounts',
  imports: [
    BankAccountFormDialog,
    ButtonDirective,
    EmptyState,
    LoadError,
    PageHeader,
    Skeleton,
    Tag,
  ],
  templateUrl: './bank-accounts.html',
})
export class BankAccounts {
  private readonly api = inject(BankAccountsService);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice.
  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getBankAccounts(suppressErrors()),
  });

  protected readonly accounts = valueOr(this.resource, []);
  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected reload(): void {
    this.resource.reload();
  }

  protected readonly dialogVisible = signal(false);
  protected readonly selected = signal<BankAccountDto | null>(null);

  protected openCreate(): void {
    this.selected.set(null);
    this.dialogVisible.set(true);
  }

  protected openEdit(account: BankAccountDto): void {
    this.selected.set(account);
    this.dialogVisible.set(true);
  }

  /**
   * Deletes an account no document names.
   *
   * <p>The server refuses with a 409 once a fiş has used it — closing is the answer then, and the
   * error interceptor says so. Not pre-checked here: the count could change between the check and
   * the delete, and the server has to hold the line regardless.</p>
   */
  protected confirmDelete(account: BankAccountDto): void {
    this.confirm.confirmDelete(() => this.api.deleteBankAccount(account.id), {
      message: this.t('bankAccount.deleteConfirm', { name: account.name }),
      successMessage: this.t('bankAccount.deleted'),
      onSuccess: () => this.resource.reload(),
    });
  }

  protected onSaved(): void {
    this.resource.reload();
  }
}
