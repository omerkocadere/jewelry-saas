import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type { CurrentAccountEntryDto, GetEntriesParams, SettlementUnit } from '@core/api/models';
import { injectT } from '@core/i18n';
import { InfiniteScroll, TableState } from '@core/ui';
import { EmptyState, InfiniteScrollFooter } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Select } from 'primeng/select';
import { SETTLEMENT_UNITS, SettlementPipe } from '@shared/valuables/settlement';

/**
 * The ledger behind a customer's balance — every movement, newest first.
 *
 * A running list with one signed amount column, not the two-column borç/alacak of a statement: a
 * statement is a document handed to the customer and closes with an arithmetic check, this is the
 * shop looking at what happened. The statement is its own screen, linked from here.
 *
 * The unit filter defaults to "all", because a card is normally read as one history rather than one
 * register at a time — and mixing units is safe here precisely because each row prints its own.
 */
@Component({
  selector: 'app-customer-entries',
  imports: [
    EmptyState,
    DatePipe,
    FormsModule,
    RouterLink,
    ButtonDirective,
    Select,
    InfiniteScroll,
    InfiniteScrollFooter,
    SettlementPipe,
  ],
  providers: [TableState],
  templateUrl: './customer-entries.html',
})
export class CustomerEntries {
  private readonly api = inject(CurrentAccountsService);
  protected readonly entries = inject(TableState<CurrentAccountEntryDto>);
  protected readonly t = injectT();

  readonly customerId = input.required<number>();

  protected readonly unit = signal<SettlementUnit | null>(null);

  protected readonly unitOptions = computed(() =>
    SETTLEMENT_UNITS.map((value) => ({ value, label: this.t(`settlementUnit.${value}`) })),
  );

  constructor() {
    this.entries.withInfiniteScroll().connectSource({
      criteria: computed(() => ({ customerId: this.customerId(), unit: this.unit() })),
      params: (c, page): GetEntriesParams => ({ ...page, Unit: c.unit }),
      fetch: (params) => this.api.getEntries(this.customerId(), params),
    });
  }

  /**
   * Positive means the customer owes more. Shown as a word beside the number, not only a colour —
   * colour alone never carries meaning, and this is the one figure that must not be misread.
   */
  protected directionLabel(amount: number): string {
    return this.t(amount > 0 ? 'currentAccount.debit' : 'currentAccount.credit');
  }

  protected amountClass(amount: number): string {
    return amount > 0 ? 'text-accent-error' : 'text-accent-success';
  }
}
