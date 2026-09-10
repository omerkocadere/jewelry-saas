import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import type { BankAccountBalanceDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ConfirmDialogHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { RouterLink } from '@angular/router';
import { SettlementPipe } from '@shared/money';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { BankAccountFormDialog } from './bank-account-form-dialog/bank-account-form-dialog';

/**
 * The shop's bank accounts: what each one is, and what stands in it.
 *
 * <p><b>Balances, and that is why this reads its own endpoint.</b> `getBankAccounts` is the picker
 * every tenant role fills a card tender from, and it carries names only on purpose — naming the
 * account money lands in is a different question from knowing how much is in it, and the shop asked
 * for the second to stay with the owner. `getBankAccountBalances` is behind the admin policy and is
 * the one this screen asks.</p>
 *
 * <p>Not a `TableState`: a shop has a handful of accounts, not a paged list, and a table with a
 * paginator under four rows is furniture. Cards at every width for the same reason the drawer and
 * fiş screens use them — this is read on a phone.</p>
 *
 * <p>Its own resource rather than `LookupData`: this figure moves on every card sale, so a cached
 * owner would go stale behind the counter — the same reason `GetBankAccountBalances` is not cacheable
 * on the server.</p>
 */
@Component({
  selector: 'app-bank-accounts',
  imports: [
    BankAccountFormDialog,
    ButtonDirective,
    EmptyState,
    LoadError,
    PageHeader,
    RouterLink,
    SettlementPipe,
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
    stream: () => this.api.getBankAccountBalances(suppressErrors()),
  });

  protected readonly accounts = valueOr(this.resource, []);
  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected reload(): void {
    this.resource.reload();
  }

  protected readonly dialogVisible = signal(false);
  protected readonly selected = signal<BankAccountBalanceDto | null>(null);

  protected openCreate(): void {
    this.selected.set(null);
    this.dialogVisible.set(true);
  }

  protected openEdit(account: BankAccountBalanceDto): void {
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
  protected confirmDelete(account: BankAccountBalanceDto): void {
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
