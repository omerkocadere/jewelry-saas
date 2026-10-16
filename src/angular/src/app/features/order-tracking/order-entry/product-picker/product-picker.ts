import { CurrencyPipe } from '@angular/common';
import { Component, computed, inject, input, model, output, signal } from '@angular/core';
import { rxResource, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { CatalogProductDto, ProductKindDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore } from '@core/state';
import { DrawerScrollBlocker } from '@core/ui';
import { heldValue } from '@core/utils/resource-value';
import { EmptyState, LoadError } from '@shared/ui';
import { debounceTime, distinctUntilChanged, map } from 'rxjs';
import { Drawer } from 'primeng/drawer';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { SelectButton } from 'primeng/selectbutton';

/** "Every kind" or "every group" in a chip row — the row's first chip, never sent. */
const ALL = 0;

/**
 * Finds the piece a customer ordered the way the staff remember it: a tap on its kind (Kolye), a tap on its
 * group (Tasma), and the pictures — or three letters of its name or of a name they call it by ("tasma",
 * "kesişen"). The web shop's products only, the ones still sold.
 *
 * <p>A drawer over the order: full screen on a phone, a side panel on a desk. Picking a product closes it
 * and hands the product to the order.</p>
 */
@Component({
  selector: 'app-product-picker',
  imports: [
    CurrencyPipe,
    Drawer,
    DrawerScrollBlocker,
    EmptyState,
    FormsModule,
    IconField,
    InputIcon,
    InputText,
    LoadError,
    SelectButton,
  ],
  templateUrl: './product-picker.html',
})
export class ProductPicker {
  private readonly api = inject(OrderTrackingService);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly kinds = input.required<readonly ProductKindDto[]>();
  readonly picked = output<CatalogProductDto>();

  protected readonly kindId = signal(ALL);
  protected readonly groupId = signal(ALL);
  protected readonly search = signal('');

  /** The search, after the typing stops — not one question a key. */
  private readonly term = toSignal(
    toObservable(this.search).pipe(
      debounceTime(250),
      map((text) => text.trim()),
      distinctUntilChanged(),
    ),
    { initialValue: '' },
  );

  protected readonly kindOptions = computed(() => [
    { id: ALL, name: this.t('orderTracking.picker.all') },
    ...this.kinds().map(({ id, name }) => ({ id, name })),
  ]);

  protected readonly groupOptions = computed(() => {
    const kind = this.kinds().find((k) => k.id === this.kindId());
    return kind?.groups.length
      ? [{ id: ALL, name: this.t('orderTracking.picker.all') }, ...kind.groups]
      : [];
  });

  private readonly productsResource = rxResource({
    params: () =>
      this.visible()
        ? {
            ActiveOnly: true,
            KindId: this.kindId() || undefined,
            GroupId: this.groupId() || undefined,
            SearchTerm: this.term() || undefined,
            PageSize: 50,
          }
        : undefined,
    // Suppressed: the drawer draws its own failure, with a retry.
    stream: ({ params }) => this.api.getOrderCatalog(params, suppressErrors()),
  });

  protected readonly page = heldValue(this.productsResource);
  protected readonly failed = computed(() => !!this.productsResource.error());
  protected readonly loading = this.productsResource.isLoading;

  protected onKind(kindId: number): void {
    this.kindId.set(kindId);
    this.groupId.set(ALL);
  }

  protected pick(product: CatalogProductDto): void {
    this.picked.emit(product);
    this.visible.set(false);
  }

  protected retry(): void {
    this.productsResource.reload();
  }
}
