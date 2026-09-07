import { Component, inject, input, model } from '@angular/core';
import { CustomersService } from '@core/api/customers/customers.service';
import type { CurrentAccountBalanceDto, CustomerOptionDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { balanceToneClass, SettlementPipe } from '@shared/money';
import { PhonePipe } from '@shared/phone';
import { EntityAutocomplete } from '@shared/ui';
import type { Observable } from 'rxjs';

/**
 * Whose fiş this is — search by name or phone, pick one, and keep their standing debt on screen.
 *
 * <p><b>The value is the customer, not their id.</b> A fiş needs the name as much as the id, and two
 * signals that must be written together are two signals that can disagree — `SaleDraft` used to
 * carry `customerId` and `customerName` side by side, with every writer obliged to remember both.
 * One object travels; the complete command takes `.id` off it at the last moment.</p>
 *
 * <p><b>Why the balance line exists.</b> The dropdown showed every open balance beside a name, and
 * the moment the seller picked one it vanished — the figure was on screen while choosing and gone
 * while agreeing the residual out loud. It came back only as a credit-limit warning, which fires for
 * customers who have a limit and stays silent for everyone else. The debt now stays put, limit or
 * no limit.</p>
 */
@Component({
  selector: 'app-customer-picker',
  imports: [EntityAutocomplete, PhonePipe, SettlementPipe],
  templateUrl: './customer-picker.html',
})
export class CustomerPicker {
  private readonly customers = inject(CustomersService);
  protected readonly t = injectT();

  readonly customer = model<CustomerOptionDto | null>(null);

  /**
   * The picked customer's open balances.
   *
   * <p>Supplied by the screen rather than kept from the pick: the screen reads credit standing the
   * moment a name goes on the fiş — it needs the limit for its own warning — and that read is the
   * authoritative one. Keeping the search result's copy instead would be a second answer to the same
   * question, which is the shape of the bug this component was written to remove.</p>
   */
  readonly balances = input<readonly CurrentAccountBalanceDto[]>([]);

  /** Red is what they owe us — the balance rule, never the profit one. */
  protected readonly tone = balanceToneClass;

  /** Two characters before the first request: one letter matches most of the book. */
  protected readonly minQueryLength = 2;

  protected readonly searchFn = (query?: string): Observable<CustomerOptionDto[]> =>
    this.customers.searchCustomers({ Term: query, Limit: 8 });
}
