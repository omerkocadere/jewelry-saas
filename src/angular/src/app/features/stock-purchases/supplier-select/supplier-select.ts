import { Component, computed, debounced, inject, model, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type { CounterpartyListItemDto, CounterpartyOptionDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state/navigation.store';
import { valueOr } from '@core/utils/resource-value';
import { Select } from 'primeng/select';
import { map } from 'rxjs';
import { CounterpartyStanding } from '../counterparty-standing/counterparty-standing';

/** How many suppliers the box lists at most: the list endpoint's own ceiling per page (`QueryParamsBase.MaxPageSize`). */
const LIMIT = 50;

/** A pause in typing long enough that a name is not asked for letter by letter. */
const TYPING_PAUSE_MS = 250;

const toOption = (supplier: CounterpartyListItemDto): CounterpartyOptionDto => ({
  id: supplier.id,
  fullName: supplier.fullName,
  role: supplier.role,
  phoneNumber: supplier.phoneNumber,
  balances: supplier.balances,
});

/**
 * Which supplier a stock purchase is from: a wholesaler or a workshop, picked from a list with a
 * search box over it — PrimeNG's `p-select` and nothing built on top of it.
 *
 * <p><b>Never the whole book.</b> The list is the first {@link LIMIT} suppliers by name, and the
 * search box asks the server for the rest by what is typed — so ten suppliers or ten thousand cost
 * the same one small read, and a supplier past the first page is found by typing, not by scrolling.
 * A shop does not have hundreds of wholesalers, so the first page is the list.</p>
 *
 * <p><b>The value is the card, not its id</b>, like the picker's: a purchase needs the name as much as
 * the id, and the open balance printed under the box is on it. It stays in the list while a search
 * narrows it to others, because the select can show only a name it finds among its options.</p>
 *
 * <p><b>Read when the panel opens, and again each time it does.</b> Nothing is asked for while the
 * box is shut: the purchases page builds two of these — its filter's and its dialog's — and a page
 * that is only being read would otherwise fetch the same fifty suppliers twice. Again each time,
 * because the balances on its rows move with every purchase, and this outlives the dialog's openings
 * — a dialog is built with its page, not when it opens — so a list read once would show the standing
 * from before the purchase just recorded. From the second opening on, the rows already there stay on
 * screen while the fresh ones are on their way.</p>
 */
@Component({
  selector: 'app-supplier-select',
  host: { class: 'flex flex-col gap-2' },
  imports: [CounterpartyStanding, FormsModule, Select],
  templateUrl: './supplier-select.html',
})
export class SupplierSelect {
  private readonly counterparties = inject(CounterpartiesService);
  protected readonly t = injectT();

  readonly counterparty = model<CounterpartyOptionDto | null>(null);

  /**
   * Not on a phone: the filter box grabbing the focus raises the keyboard over the very list the
   * jeweler opened to read. There the list comes first, and the box is a tap away.
   */
  protected readonly isMobile = inject(NavigationStore).isMobile;

  /** What is typed in the box; empty is the first {@link LIMIT} by name. */
  protected readonly term = signal('');

  /**
   * What is typed, once the typing has paused — `debounced`, the way `TableState` holds a list's
   * filters back. An emptied box does not wait: nothing is being typed, and the first page it goes
   * back to is the one the next opening shows.
   */
  private readonly asked = debounced(
    () => this.term().trim(),
    (term) =>
      term ? new Promise<void>((resume) => setTimeout(resume, TYPING_PAUSE_MS)) : undefined,
  );

  /** The panel has been shown once. Until then there is no list, and nothing asks for one. */
  private readonly opened = signal(false);

  /**
   * Not suppressed: the select has no inline error state, so the interceptor's toast is its only
   * report, and `valueOr` keeps a failure an empty list rather than a throw inside change detection.
   * Idle — `undefined`, the one value that sends nothing — until the box is first opened.
   */
  protected readonly suppliers = rxResource({
    params: () => (this.opened() && this.asked.hasValue() ? this.asked.value() : undefined),
    stream: ({ params: SearchTerm }) =>
      this.counterparties
        .getCounterparties({
          SuppliersOnly: true,
          SearchTerm: SearchTerm || undefined,
          PageSize: LIMIT,
        })
        .pipe(map((page) => page.items.map((supplier) => toOption(supplier)))),
  });

  private readonly found = valueOr(this.suppliers, [] as CounterpartyOptionDto[]);

  protected readonly options = computed(() => {
    const picked = this.counterparty();
    const found = this.found();

    return picked && !found.some((s) => s.id === picked.id) ? [picked, ...found] : found;
  });

  /**
   * What a panel with no rows says: that the list is on its way — the first opening has nothing to
   * show while it is read — or that nothing matches.
   */
  protected readonly emptyMessage = computed(() =>
    this.t(this.suppliers.isLoading() ? 'common.loading' : 'counterparty.noSupplierMatch'),
  );

  /**
   * The panel is on screen. The first time is what starts the list being read at all; every later
   * one reads it again — `reload()`, which keeps the rows up meanwhile and does nothing to a
   * resource that has not been asked yet.
   */
  protected onShown(): void {
    if (this.opened()) this.suppliers.reload();
    else this.opened.set(true);
  }
}
