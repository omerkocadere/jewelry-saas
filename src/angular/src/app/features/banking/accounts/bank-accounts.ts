import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import type { BankAccountBalanceDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state';
import { suppressErrors } from '@core/interceptors';
import { ConfirmDialogHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Router, RouterLink } from '@angular/router';
import { SettlementPipe } from '@shared/money';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { BankAccountFormDialog } from './bank-account-form-dialog/bank-account-form-dialog';

/**
 * The tenant's bank accounts: what each one is, and what stands in it.
 *
 * <p><b>Balances, and that is why this reads its own endpoint.</b> `getBankAccounts` is the picker
 * every tenant role fills a card tender from, and it carries names only on purpose — naming the
 * account money lands in is a different question from knowing how much is in it, and the tenant asked
 * for the second to stay with the owner. `getBankAccountBalances` is behind the admin policy and is
 * the one this screen asks.</p>
 *
 * <p><b>A table on a desk, cards on a phone</b> — the split `vault-list` and `balance-list` already
 * make, and for the reason they make it: six fields laid out as a card wastes most of a 1920px row
 * and leaves the eye crossing the screen per account, while a table at 375px scrolls sideways. What
 * neither needs here is a <b>paginator</b>: the endpoint returns every account, a tenant has a handful,
 * and a pager under four rows is furniture. No `TableState` either — that is required of a
 * `[lazy]` table, and this one is not.</p>
 *
 * <p>Its own resource rather than `LookupData`: this figure moves on every card sale, so a cached
 * owner would go stale behind the counter — the same reason `GetBankAccountBalances` is not cacheable
 * on the server.</p>
 */
@Component({
  selector: 'app-bank-accounts',
  imports: [
    NgTemplateOutlet,
    BankAccountFormDialog,
    ButtonDirective,
    EmptyState,
    LoadError,
    PageHeader,
    RouterLink,
    SettlementPipe,
    Skeleton,
    TableModule,
    Tag,
  ],
  templateUrl: './bank-accounts.html',
})
export class BankAccounts {
  private readonly api = inject(BankAccountsService);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly nav = inject(NavigationStore);
  private readonly router = inject(Router);
  protected readonly t = injectT();

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice.
  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getBankAccountBalances(suppressErrors()),
  });

  // The fallback is typed rather than a bare `[]`: inferred as `never[]`, the union it forms with the
  // real rows is not assignable to `p-table`'s `[value]`, and the card list only ever hid that.
  protected readonly accounts = valueOr(this.resource, [] as BankAccountBalanceDto[]);
  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected reload(): void {
    this.resource.reload();
  }

  protected readonly dialogVisible = signal(false);
  protected readonly selected = signal<BankAccountBalanceDto | null>(null);

  /**
   * The table's row click. A method rather than a `routerLink` on the row: a `tr` takes no directive
   * that navigates, and the phone card keeps a real anchor — which is where the middle-click and the
   * long-press a link owes the reader still live.
   */
  protected openMovements(id: number): void {
    void this.router.navigate(['/bank/accounts', id]);
  }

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
