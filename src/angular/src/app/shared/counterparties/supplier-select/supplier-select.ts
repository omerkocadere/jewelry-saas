import { Component, inject, model } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type { CounterpartyListItemDto, CounterpartyOptionDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state/navigation.store';
import { valueOr } from '@core/utils/resource-value';
import { Select } from 'primeng/select';
import { EMPTY, expand, reduce, type Observable } from 'rxjs';
import { CounterpartyStanding } from '../counterparty-standing/counterparty-standing';

/** The list endpoint's own ceiling per page (`QueryParamsBase.MaxPageSize`). */
const PAGE_SIZE = 50;

const toOption = (supplier: CounterpartyListItemDto): CounterpartyOptionDto => ({
  id: supplier.id,
  fullName: supplier.fullName,
  role: supplier.role,
  phoneNumber: supplier.phoneNumber,
  balances: supplier.balances,
});

/**
 * Which supplier a stock purchase is from: a wholesaler or a workshop, picked from the list of all
 * of them, with a search box over it — PrimeNG's `p-select` and nothing built on top of it.
 *
 * <p><b>A shop has a handful of suppliers, so the whole list is loaded once</b> — in pages of fifty
 * until the last — and the box filters it where it sits. Nobody has to remember a name, and nobody is
 * told "no match" about a supplier that was simply past the first page. The customer book is the
 * other case: too long for that, it stays an autocomplete (`app-counterparty-picker`).</p>
 *
 * <p><b>The value is the card, not its id</b>, like the picker's: a purchase needs the name as much as
 * the id, and the open balance printed under the box is on it.</p>
 *
 * <p><b>Read again each time the panel opens.</b> The balances on its rows move with every purchase,
 * and this outlives the dialog's openings — a dialog is built with its page, not when it opens — so a
 * list read once would show the standing from before the purchase just recorded. The rows already
 * there stay on screen while the fresh ones are on their way.</p>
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

  /**
   * Not suppressed: the select has no inline error state, so the interceptor's toast is its only
   * report, and `valueOr` keeps a failure an empty list rather than a throw inside change detection.
   */
  protected readonly suppliers = rxResource({ stream: () => this.everySupplier() });

  protected readonly options = valueOr(this.suppliers, [] as CounterpartyOptionDto[]);

  private everySupplier(): Observable<CounterpartyOptionDto[]> {
    const page = (PageNumber: number) =>
      this.counterparties.getCounterparties({
        SuppliersOnly: true,
        PageNumber,
        PageSize: PAGE_SIZE,
      });

    return page(1).pipe(
      expand((last) => (last.hasNextPage ? page(last.pageNumber + 1) : EMPTY)),
      reduce((all, last) => [...all, ...last.items.map(toOption)], [] as CounterpartyOptionDto[]),
    );
  }
}
