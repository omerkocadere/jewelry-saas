import { Component, computed, debounced, inject, input, model, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { FormValueControl } from '@angular/forms/signals';
import type { CatalogProductDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state/navigation.store';
import { valueOr } from '@core/utils/resource-value';
import { Select } from 'primeng/select';
import { map } from 'rxjs';

/** How many products the box lists at most: the catalogue endpoint's own ceiling per page. */
const LIMIT = 50;

/** A pause in typing long enough that a name is not asked for letter by letter. */
const TYPING_PAUSE_MS = 250;

/**
 * The order list's product filter: one product of the catalogue, and only its orders — "Tasma'da 14
 * ürün var, birini seçin". PrimeNG's `p-select` with a search box over it, as the supplier box is.
 *
 * <p><b>Narrowed by the kind and group picked beside it</b>, so the Tasma's fourteen are the list.
 * What is typed in the box goes to the server, which finds a product by its name or the shop's other
 * names for it ("tasma", "F İbrahim"); retired products are listed too, since old orders point at
 * them.</p>
 *
 * <p><b>The value is the product's id</b>, the one kept in the address. The product itself is read
 * by that id as well, so a list opened from a link names its product before the box is ever opened —
 * and the search line under the panel can say which product's letters it looks at.</p>
 */
@Component({
  selector: 'app-order-product-filter',
  imports: [FormsModule, Select],
  templateUrl: './product-filter.html',
})
export class OrderProductFilter implements FormValueControl<number | null> {
  private readonly api = inject(OrderTrackingService);
  protected readonly t = injectT();

  readonly value = model<number | null>(null);
  readonly kindId = input<number | null>(null);
  readonly groupId = input<number | null>(null);

  /** Not on a phone: the filter box grabbing the focus raises the keyboard over the list. */
  protected readonly isMobile = inject(NavigationStore).isMobile;

  /** What is typed in the box; empty is the first {@link LIMIT} by name. */
  protected readonly term = signal('');

  private readonly asked = debounced(
    () => this.term().trim(),
    (term) =>
      term ? new Promise<void>((resume) => setTimeout(resume, TYPING_PAUSE_MS)) : undefined,
  );

  /** The panel has been shown once. Until then there is no list, and nothing asks for one. */
  protected readonly opened = signal(false);

  /**
   * Not suppressed: the select has no inline error state, so the interceptor's toast is its only
   * report. Idle until the box is first opened.
   */
  protected readonly products = rxResource({
    params: () =>
      this.opened() && this.asked.hasValue()
        ? {
            KindId: this.kindId() ?? undefined,
            GroupId: this.groupId() ?? undefined,
            SearchTerm: this.asked.value() || undefined,
            PageSize: LIMIT,
          }
        : undefined,
    stream: ({ params }) => this.api.getOrderCatalog(params).pipe(map((page) => page.items)),
  });
  private readonly found = valueOr(this.products, [] as CatalogProductDto[]);

  private readonly pickedResource = rxResource({
    params: () => {
      const id = this.value();
      return id === null ? undefined : id;
    },
    stream: ({ params: id }) =>
      this.api
        .getOrderCatalog({ Ids: [id], PageSize: 1 })
        .pipe(map((page) => page.items[0] ?? null)),
  });
  private readonly pickedRead = valueOr(this.pickedResource, null);

  /** The chosen product, once read; null while nothing is chosen. */
  readonly picked = computed(() => {
    const id = this.value();
    if (id === null) return null;
    const listed = this.found().find((p) => p.id === id);
    return listed !== undefined ? listed : this.pickedRead();
  });

  /** The chosen product stays among the options while a search narrows them to others. */
  protected readonly options = computed(() => {
    const picked = this.picked();
    const found = this.found();
    return picked && !found.some((p) => p.id === picked.id) ? [picked, ...found] : found;
  });

  protected readonly emptyMessage = computed(() =>
    this.t(this.products.isLoading() ? 'common.loading' : 'orderTracking.picker.none'),
  );
}
