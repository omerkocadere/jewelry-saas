import { Component, computed, inject, input, signal } from '@angular/core';
import { rxResource, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type {
  CatalogFulfilment,
  CatalogProductDto,
  OrderTrackingSetupDto,
  ProductGroupDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ToastHelper } from '@core/ui';
import { heldValue } from '@core/utils/resource-value';
import { EmptyState, LoadError } from '@shared/ui';
import { debounceTime, distinctUntilChanged, lastValueFrom, map } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { Checkbox } from 'primeng/checkbox';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Paginator, type PaginatorState } from 'primeng/paginator';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Tag } from 'primeng/tag';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { FULFILMENTS, labelled } from '../../order-labels';

const PAGE_SIZE = 50;

/**
 * The web shop's products, each given what the shop's sheet wrote beside it by hand on every order: its
 * kind, its groups, stock or drawing, and the names the staff call it by. Set once here, every order of
 * the product carries it.
 *
 * <p>Each choice saves as it is made. Fourteen necklaces of one group are ticked and classified at once
 * from the bar above the list.</p>
 */
@Component({
  selector: 'app-catalog-tab',
  imports: [
    ButtonDirective,
    Checkbox,
    EmptyState,
    FormsModule,
    IconField,
    InputIcon,
    InputText,
    LoadError,
    Paginator,
    Select,
    SelectButton,
    Tag,
    ToggleSwitch,
  ],
  templateUrl: './catalog-tab.html',
})
export class CatalogTab {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly setup = input.required<OrderTrackingSetupDto>();

  protected readonly kinds = computed(() => this.setup().kinds);
  protected readonly fulfilmentOptions = computed(() =>
    labelled(FULFILMENTS, 'fulfilment', this.t),
  );

  /** Group names for a closed list: "Eş, Aile". */
  protected groupNames(ids: readonly number[] | null | undefined): string {
    const names = new Map(
      this.kinds()
        .flatMap((k) => k.groups)
        .map((g) => [g.id, g.name]),
    );
    return (ids ?? [])
      .map((id) => names.get(id) ?? '')
      .filter(Boolean)
      .join(', ');
  }

  /** The groups a product of this kind may sit in: that kind's own. */
  protected groupsOf(kindId: number | null): ProductGroupDto[] {
    return this.kinds().find((kind) => kind.id === kindId)?.groups ?? [];
  }

  // ── the question ─────────────────────────────────────────────────────────

  protected readonly search = signal('');
  protected readonly kindFilter = signal<number | null>(null);
  protected readonly unclassifiedOnly = signal(false);
  protected readonly first = signal(0);

  private readonly term = toSignal(
    toObservable(this.search).pipe(
      debounceTime(250),
      map((text) => text.trim()),
      distinctUntilChanged(),
    ),
    { initialValue: '' },
  );

  private readonly productsResource = rxResource({
    params: () => ({
      SearchTerm: this.term() || undefined,
      KindId: this.kindFilter() ?? undefined,
      UnclassifiedOnly: this.unclassifiedOnly() || undefined,
      PageNumber: Math.floor(this.first() / PAGE_SIZE) + 1,
      PageSize: PAGE_SIZE,
    }),
    // Suppressed: the tab draws its own failure, with a retry.
    stream: ({ params }) => this.api.getOrderCatalog(params, suppressErrors()),
  });

  protected readonly page = heldValue(this.productsResource);
  protected readonly failed = computed(() => !!this.productsResource.error());
  protected readonly pageSize = PAGE_SIZE;

  protected onPage(state: PaginatorState): void {
    this.first.set(state.first ?? 0);
  }

  protected reload(): void {
    this.productsResource.reload();
  }

  // ── one product, saved as it is changed ──────────────────────────────────

  protected readonly saving = signal<number | null>(null);

  protected async save(
    product: CatalogProductDto,
    change: Partial<Pick<CatalogProductDto, 'kindId' | 'groupIds' | 'fulfilment' | 'aliases'>>,
  ): Promise<void> {
    const next = { ...product, ...change };
    // A product moved to another kind leaves the groups of the old one.
    if ('kindId' in change && change.kindId !== product.kindId) {
      const allowed = new Set(this.groupsOf(next.kindId).map((g) => g.id));
      next.groupIds = next.groupIds.filter((id) => allowed.has(id));
    }
    this.saving.set(product.id);
    try {
      await lastValueFrom(
        this.api.updateCatalogProduct(product.id, {
          id: product.id,
          kindId: next.kindId,
          groupIds: next.groupIds,
          fulfilment: next.fulfilment,
          aliases: next.aliases?.trim() || null,
        }),
      );
    } catch {
      // The interceptor said why; the read below shows what is stored.
    } finally {
      this.saving.set(null);
      this.reload();
    }
  }

  // ── many at once ─────────────────────────────────────────────────────────

  protected readonly selected = signal<ReadonlySet<number>>(new Set());
  protected readonly bulkKind = signal<number | null>(null);
  protected readonly bulkGroups = signal<number[]>([]);
  protected readonly bulkFulfilment = signal<CatalogFulfilment | null>(null);
  protected readonly applying = signal(false);

  protected toggle(id: number, on: boolean): void {
    this.selected.update((set) => {
      const next = new Set(set);
      if (on) next.add(id);
      else next.delete(id);
      return next;
    });
  }

  protected clearSelection(): void {
    this.selected.set(new Set());
  }

  protected selectPage(): void {
    this.selected.set(new Set(this.page()?.items.map((p) => p.id) ?? []));
  }

  protected readonly canApply = computed(
    () =>
      this.selected().size > 0 &&
      (this.bulkKind() !== null || this.bulkGroups().length > 0 || this.bulkFulfilment() !== null),
  );

  protected async apply(): Promise<void> {
    this.applying.set(true);
    try {
      await lastValueFrom(
        this.api.classifyCatalogProducts({
          productIds: [...this.selected()],
          kindId: this.bulkKind(),
          addGroupIds: this.bulkGroups(),
          fulfilment: this.bulkFulfilment(),
        }),
      );
      this.toast.success(
        this.t('orderTracking.catalog.classified', { count: this.selected().size }),
      );
      this.selected.set(new Set());
      this.bulkGroups.set([]);
    } catch {
      // The interceptor said why.
    } finally {
      this.applying.set(false);
      this.reload();
    }
  }
}
