import { Component, computed, inject, input, model } from '@angular/core';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type { CurrentAccountBalanceDto, CounterpartyOptionDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { balanceToneClass, SettlementPipe } from '@shared/money';
import { PhonePipe } from '@shared/phone';
import { EntityAutocomplete } from '@shared/ui';
import type { Observable } from 'rxjs';

/** Eight matches fit a phone's panel; a customer is found by typing, so no more are wanted. */
const CUSTOMER_LIMIT = 8;

/** A supplier list is shown whole, up to the ceiling the search handler enforces (its `MaxLimit`). */
const SUPPLIER_LIMIT = 25;

/**
 * Whose fiş this is — search by name or phone, pick one, and keep their standing debt on screen.
 *
 * <p><b>The value is the customer, not their id.</b> A fiş needs the name as much as the id, and two
 * signals that must be written together are two signals that can disagree — `SaleDraft` used to
 * carry `counterpartyId` and `counterpartyName` side by side, with every writer obliged to remember both.
 * One object travels; the complete command takes `.id` off it at the last moment.</p>
 *
 * <p><b>Why the balance line exists.</b> The dropdown showed every open balance beside a name, and
 * the moment the seller picked one it vanished — the figure was on screen while choosing and gone
 * while agreeing the residual out loud. It came back only as a credit-limit warning, which fires for
 * customers who have a limit and stays silent for everyone else. The debt now stays put, limit or
 * no limit.</p>
 */
@Component({
  selector: 'app-counterparty-picker',
  host: { class: 'flex flex-col gap-2' },
  imports: [EntityAutocomplete, PhonePipe, SettlementPipe],
  templateUrl: './counterparty-picker.html',
})
export class CounterpartyPicker {
  private readonly counterparties = inject(CounterpartiesService);
  protected readonly t = injectT();

  readonly counterparty = model<CounterpartyOptionDto | null>(null);

  /**
   * Narrows the search to wholesalers and workshops — the picker of a stock purchase, which may
   * name no other card. Off, it finds every card the caller may see.
   *
   * <p>A shop has a handful of suppliers and nobody should have to remember one's name, so this
   * picker also opens on its list — the chevron, or a focused empty box — where the customer book,
   * too long for that, waits for two characters.</p>
   *
   * <p>The server decides who sees a supplier's card at all (`CustomerAccess`); this only asks it
   * for fewer rows.</p>
   */
  readonly suppliersOnly = input(false);

  protected readonly placeholder = computed(() =>
    this.t(this.suppliersOnly() ? 'counterparty.findSupplier' : 'sale.findCustomer'),
  );

  protected readonly emptyMessage = computed(() =>
    this.t(this.suppliersOnly() ? 'counterparty.noSupplierMatch' : 'sale.noCustomerMatch'),
  );

  /**
   * The screen's own credit-standing read, or <c>null</c> while it has yet to answer.
   *
   * <p>Nullable rather than an empty array, because the two mean opposite things: an empty array is
   * a customer who owes nothing, and showing that while the read is still in flight is what made
   * the line flicker in — absent on the pick, present a fifth of a second later.</p>
   */
  readonly balances = input<readonly CurrentAccountBalanceDto[] | null>(null);

  /**
   * What to print: the fresher read once it lands, and until then what the pick already knew.
   *
   * <p>Not two sources of one figure — one figure with a head start. The search result carries the
   * same balances the standing read returns, milliseconds earlier, so the line is right from the
   * first frame and simply stays right. An errored standing read falls back the same way, which is
   * better than a debt disappearing because a fetch failed.</p>
   */
  protected readonly openBalances = computed(
    () => this.balances() ?? this.counterparty()?.balances ?? [],
  );

  /** Red is what they owe us — the balance rule, never the profit one. */
  protected readonly tone = balanceToneClass;

  /** Two characters before the first request: one letter matches most of the book. */
  protected readonly minQueryLength = 2;

  protected readonly searchFn = (query?: string): Observable<CounterpartyOptionDto[]> =>
    this.counterparties.searchCounterparties({
      Term: query,
      Limit: this.suppliersOnly() ? SUPPLIER_LIMIT : CUSTOMER_LIMIT,
      SuppliersOnly: this.suppliersOnly() || undefined,
    });
}
