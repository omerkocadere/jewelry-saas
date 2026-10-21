import { CurrencyPipe, DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, effect, inject, signal, viewChild } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { disabled, form, maxLength } from '@angular/forms/signals';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import type {
  CatalogFulfilment,
  GetTrackedOrdersParams,
  OrderChannel,
  OrderKind,
  OrderSearchScope,
  PaginatedListOfTrackedOrderListItemDto,
  TrackedOrderListItemDto,
  TrackedOrderStatus,
  TurkeyCity,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { NavigationStore, SessionStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective, type Criteria } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { PhonePipe } from '@shared/phone';
import {
  EmptyState,
  Explain,
  FilterPanel,
  InfiniteScrollFooter,
  LoadError,
  PageHeader,
} from '@shared/ui';
import { format } from 'date-fns';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { Tooltip } from 'primeng/tooltip';
import { OrderArrivals } from '../order-arrivals';
import { OrderDetail } from '../order-detail/order-detail';
import {
  FULFILMENTS,
  labelled,
  ORDER_CHANNELS,
  ORDER_KINDS,
  statusSeverity,
} from '../order-labels';
import { OrderProductFilter } from './product-filter/product-filter';

/** The list's tabs: what the shop is working on, what is on its way, and the rest. */
const VIEWS = ['open', 'shipped', 'closed', 'all'] as const;
type View = (typeof VIEWS)[number];

const STATUSES_OF: Record<View, TrackedOrderStatus[] | undefined> = {
  open: ['Open'],
  shipped: ['Shipped'],
  closed: ['Delivered', 'Cancelled', 'Returned'],
  all: undefined,
};

/** What the filter panel holds — every one of it in the address, so a search opens in a second tab as it is. */
interface Filters {
  search: string;
  channel: OrderChannel | null;
  /** A new sale or a resend after a return — not the product's kind, which is `productKindId`. */
  orderKind: OrderKind | null;
  productKindId: number | null;
  productGroupId: number | null;
  fulfilment: CatalogFulfilment | null;
  productId: number | null;
  /** A stage's id, or 0 for "no stage given yet". */
  stageId: number | null;
  /** True or nothing: an unset switch is no filter, and the badge must not count it. */
  urgentOnly: true | null;
  /** The parcel's province and district — the sheet's "ALICI İL" and "ALICI İLÇE". */
  city: string | null;
  district: string | null;
}

/** Where the search box looks; "Everywhere" is the box's default and stays out of the address. */
const SEARCH_SCOPES: readonly OrderSearchScope[] = [
  'Everywhere',
  'Personalization',
  'Customer',
  'Phone',
  'Number',
];

/** Past this many days in the shop an order is late — the sheet's "sevk gecikme" turned red. */
const LATE_AFTER_DAYS = 3;

/**
 * Every order of the shop, both channels, in one list: the panel's front page, kept open at the counter.
 *
 * <p><b>Found by the letters on a piece.</b> The search box takes "N K C", "NKC" or "n,k,c" alike, a name
 * with or without its marks, a phone, an order number — the server folds them one way
 * (`OrderSearchText`). Never by a product's name or a place: the kind, group, product, province and
 * district filters find those, and the letters are looked for on the piece they chose. While something
 * is typed, a choice under the panel says where the box looks — and narrows it: "nkc" in what is
 * written only, so Cüneyt Dinkçi stops answering.</p>
 *
 * <p><b>Every filter is in the address</b>, so Enter in the search box sends the search to a tab of its own
 * and this list lets go of it — the shop's Alt+Tab between its main list and a lookup.</p>
 *
 * <p><b>New orders ring.</b> A web order the sync takes in, or one a colleague types, refreshes the list
 * and — when the switch is on — plays the till's "cıng" ({@link OrderArrivals}).</p>
 *
 * <p><b>An order opens over the list</b>, in a drawer ({@link OrderDetail}): the filters and the place in
 * the list stay put while the shop goes from one order to the next. A row's number is also a link —
 * `?order=` — so a second tab or a link sent to a colleague opens the list on that order.</p>
 *
 * <p>Two lines an order on a phone, the picture first; a table on a desk.</p>
 */
@Component({
  selector: 'app-order-list',
  imports: [
    ButtonDirective,
    Card,
    CurrencyPipe,
    DatePipe,
    EmptyState,
    Explain,
    FilterPanel,
    FormsModule,
    IconField,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputIcon,
    InputText,
    LoadError,
    NgTemplateOutlet,
    OrderDetail,
    OrderProductFilter,
    PageHeader,
    PhonePipe,
    RouterLink,
    Select,
    SelectButton,
    SIGNAL_FORM,
    TableModule,
    TableStateDirective,
    Tag,
    ToggleSwitch,
    Tooltip,
  ],
  providers: [TableState, OrderArrivals],
  templateUrl: './order-list.html',
})
export class OrderList {
  private readonly api = inject(OrderTrackingService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  protected readonly orders = inject(
    TableState<TrackedOrderListItemDto, PaginatedListOfTrackedOrderListItemDto>,
  );
  protected readonly arrivals = inject(OrderArrivals);
  protected readonly nav = inject(NavigationStore);
  protected readonly isOwner = inject(SessionStore).isTenantAdmin;
  protected readonly t = injectT();

  protected readonly lateAfterDays = LATE_AFTER_DAYS;
  protected readonly statusSeverity = statusSeverity;

  // ── what the filters choose from ─────────────────────────────────────────

  private readonly setupResource = rxResource({ stream: () => this.api.getOrderTrackingSetup() });
  private readonly setup = valueOr(this.setupResource, null);

  protected readonly kindOptions = computed(() => this.setup()?.kinds ?? []);
  protected readonly groupOptions = computed(() => {
    const kindId = this.draft().productKindId;
    return (this.setup()?.kinds ?? [])
      .filter((kind) => kindId === null || kind.id === kindId)
      .flatMap((kind) => kind.groups);
  });
  /** Whether the shop has set up any group at all — an empty group list then says why it is empty. */
  protected readonly anyGroup = computed(() =>
    (this.setup()?.kinds ?? []).some((kind) => kind.groups.length > 0),
  );
  protected readonly anyStage = computed(() =>
    (this.setup()?.stages ?? []).some((stage) => stage.isActive),
  );
  /** Every stage, for the drawer's piece-by-piece picker. */
  protected readonly stages = computed(() => this.setup()?.stages ?? []);
  protected readonly stageOptions = computed(() => [
    { id: 0, name: this.t('orderTracking.list.withoutStage') },
    ...(this.setup()?.stages ?? []).filter((stage) => stage.isActive),
  ]);
  protected readonly channelOptions = computed(() => labelled(ORDER_CHANNELS, 'channel', this.t));
  protected readonly orderKindOptions = computed(() => labelled(ORDER_KINDS, 'kind', this.t));
  protected readonly fulfilmentOptions = computed(() =>
    labelled(FULFILMENTS, 'fulfilment', this.t),
  );
  /** Where the box can look — the choice under the panel while something is typed. */
  protected readonly scopeOptions = computed(() =>
    SEARCH_SCOPES.map((value) => ({
      value,
      label: this.t(`orderTracking.list.searchIn.${value}`),
    })),
  );

  // The place list both channels store their provinces and districts by, so a pick matches exactly.
  private readonly placesResource = rxResource({ stream: () => this.api.getTurkeyPlaces() });
  private readonly places = valueOr(this.placesResource, [] as TurkeyCity[]);
  // As `{ name }`, not bare strings: the select's own filtering folds marks only for labelled options,
  // and "istanbul" typed would otherwise miss "İstanbul".
  protected readonly cityOptions = computed(() =>
    this.places().map((place) => ({ name: place.city })),
  );
  protected readonly districtOptions = computed(() => {
    const city = this.draft().city;
    const districts = city ? this.places().find((place) => place.city === city)?.districts : [];
    return (districts ?? []).map((name) => ({ name }));
  });

  protected readonly viewOptions = computed(() =>
    VIEWS.map((value) => ({ value, label: this.t(`orderTracking.list.view.${value}`) })),
  );

  // ── the question, read from and written back to the address ──────────────

  private static noFilters(): Filters {
    return {
      search: '',
      channel: null,
      orderKind: null,
      productKindId: null,
      productGroupId: null,
      fulfilment: null,
      productId: null,
      stageId: null,
      urgentOnly: null,
      city: null,
      district: null,
    };
  }

  /** The tab — asked at once, kept out of the debounced filters and out of "clear", as a period is. */
  protected readonly view = signal<View>(this.fromAddress().view);

  private readonly draft = signal<Filters>(this.fromAddress().filters);

  /**
   * Where the box looks — part of the search, not a filter of its own: kept out of the criteria, so it
   * is neither counted on the badge nor cleared, and asked at once like the tab.
   */
  protected readonly searchIn = signal<OrderSearchScope>(this.fromAddress().searchIn);

  // ── the order open in the drawer ─────────────────────────────────────────

  /** The order open over the list. */
  protected readonly openOrderId = signal<number | null>(this.fromAddress().order);

  /**
   * The order a link opened the list on — kept in the address while it is open, so the address the
   * effect below writes does not drop it before the drawer has shown it; let go of once it closes.
   */
  private readonly linkedOrder = signal<number | null>(this.fromAddress().order);

  /** Something was saved in the drawer: the list is asked again once it closes. */
  private orderChanged = false;

  protected onOrderChange(orderId: number | null): void {
    this.openOrderId.set(orderId);
    if (orderId !== null) return;
    this.linkedOrder.set(null);
    if (this.orderChanged) {
      this.orderChanged = false;
      this.orders.refresh();
    }
  }

  protected onOrderSaved(): void {
    this.orderChanged = true;
  }

  /** The address that opens the list on one order — what a row's number links to, for a second tab. */
  protected orderLink(orderId: number): string {
    return this.router.serializeUrl(
      this.router.createUrlTree(['/order-tracking'], { queryParams: { order: orderId } }),
    );
  }

  /**
   * A plain click opens the order over the list; Ctrl, Shift or a middle click leave the link to the
   * browser, which opens it in a tab of its own.
   */
  protected openOrder(event: MouseEvent, orderId: number): void {
    event.stopPropagation();
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;
    event.preventDefault();
    this.openOrderId.set(orderId);
  }

  protected readonly filterForm = form(this.draft, (path) => {
    maxLength(path.search, 100);
    // A district is one province's: there is nothing to pick from until the province is.
    disabled(path.district, { when: ({ valueOf }) => valueOf(path.city) === null });
  });

  constructor() {
    this.orders
      .withInfiniteScroll(() => this.nav.isMobile())
      .withPageSize(25)
      .connectSource({
        criteria: this.draft,
        clear: () => this.draft.set(OrderList.noFilters()),
        params: (f, page): GetTrackedOrdersParams => ({
          ...page,
          Statuses: STATUSES_OF[this.view()],
          SearchTerm: f.search?.trim() || undefined,
          SearchIn: this.searchedIn(f.search),
          Channel: f.channel ?? undefined,
          Kind: f.orderKind ?? undefined,
          ProductKindId: f.productKindId ?? undefined,
          ProductGroupId: f.productGroupId ?? undefined,
          Fulfilment: f.fulfilment ?? undefined,
          ProductId: f.productId ?? undefined,
          StageId: f.stageId ? f.stageId : undefined,
          WithoutStage: f.stageId === 0 ? true : undefined,
          UrgentOnly: f.urgentOnly || undefined,
          City: f.city ?? undefined,
          District: f.district ?? undefined,
        }),
        // Suppressed: the list draws its own failure, with a retry.
        fetch: (params) => this.api.getTrackedOrders(params, suppressErrors()),
      });

    // The address follows the question, so a second tab — or a link sent to a colleague — opens the same.
    effect(() => {
      const queryParams = {
        ...this.toAddress(this.view(), this.orders.appliedCriteria() as Criteria<Filters>),
        order: this.linkedOrder(),
      };
      void this.router.navigate([], { queryParams, replaceUrl: true });
    });

    // A new order: the list is asked again — from the top on a phone, where new orders are.
    this.arrivals.arrived$.pipe(takeUntilDestroyed()).subscribe(() => this.orders.refresh());
  }

  protected setUrgentOnly(on: boolean): void {
    this.draft.update((draft) => ({ ...draft, urgentOnly: on ? true : null }));
  }

  private readonly productFilter = viewChild.required(OrderProductFilter);

  /**
   * A group belongs to one kind, a product to its kind and groups: picking another kind lets go of a
   * group and a product of the old one. One write, so one request.
   */
  protected onKindChange(kindId: number | null): void {
    this.draft.update((draft) => {
      const productGroupId =
        kindId !== null &&
        !this.setup()
          ?.kinds.find((kind) => kind.id === kindId)
          ?.groups.some((group) => group.id === draft.productGroupId)
          ? null
          : draft.productGroupId;
      return {
        ...draft,
        productKindId: kindId,
        productGroupId,
        productId: this.productFits(kindId, productGroupId) ? draft.productId : null,
      };
    });
  }

  protected onGroupChange(groupId: number | null): void {
    this.draft.update((draft) => ({
      ...draft,
      productGroupId: groupId,
      productId: this.productFits(draft.productKindId, groupId) ? draft.productId : null,
    }));
  }

  /** Whether the chosen product is of this kind and in this group — any, where none is picked. */
  private productFits(kindId: number | null, groupId: number | null): boolean {
    const product = this.productFilter().picked();
    return (
      !product ||
      ((kindId === null || product.kindId === kindId) &&
        (groupId === null || product.groupIds.includes(groupId)))
    );
  }

  /** Another province lets go of a district of the old one — one write, so one request. */
  protected onCityChange(city: string | null): void {
    this.draft.update((draft) => ({
      ...draft,
      city,
      district: city === draft.city ? draft.district : null,
    }));
  }

  /** The place to send with the search: none for everywhere, and none for an empty box. */
  private searchedIn(search: string | undefined): OrderSearchScope | undefined {
    const scope = this.searchIn();
    return search?.trim() && scope !== 'Everywhere' ? scope : undefined;
  }

  /** Whether the choice of where to look is shown: only while something is typed. */
  protected readonly searching = computed(() => !!this.draft().search.trim());

  /**
   * What the choice cannot say on its own, while the box looks at what is written: what "everywhere"
   * holds — the phone only when asked for — that a product's name is never searched, since that is
   * what people try first, and which pieces the letters are looked for on when a piece filter is set.
   */
  protected readonly searchNote = computed(() => {
    const f = this.draft();
    const scope = this.searchIn();
    if (!f.search.trim() || (scope !== 'Everywhere' && scope !== 'Personalization')) return null;
    const setup = this.setup();
    const kind = setup?.kinds.find((k) => k.id === f.productKindId);
    const group = setup?.kinds.flatMap((k) => k.groups).find((g) => g.id === f.productGroupId);
    const stage =
      f.stageId === 0
        ? this.t('orderTracking.list.withoutStage')
        : setup?.stages.find((s) => s.id === f.stageId)?.name;
    const pieces = [
      this.productFilter().picked()?.name ?? kind?.name,
      group?.name,
      f.fulfilment ? this.t(`orderTracking.fulfilment.${f.fulfilment}`) : undefined,
      stage,
    ].filter((part): part is string => !!part);
    const what = this.t(`orderTracking.list.searchNote.${scope}`);
    return pieces.length
      ? `${what} ${this.t('orderTracking.list.searchNote.pieces', { pieces: pieces.join(' · ') })}`
      : what;
  });

  /**
   * Enter on a desk opens the search in a tab of its own; a blank box opens nothing, so a reflex Enter
   * costs no tab. A phone has no second tab to go to — there it only puts the keyboard away.
   */
  protected onSearchEnter(event: Event): void {
    event.preventDefault();
    if (this.nav.isMobile()) {
      (event.target as HTMLElement).blur();
      return;
    }
    if (this.draft().search.trim()) this.openInNewTab();
  }

  /** The same list, with everything chosen, in a tab of its own — and this one back to the whole list. */
  protected openInNewTab(): void {
    const tree = this.router.createUrlTree(['/order-tracking'], {
      queryParams: this.toAddress(this.view(), this.draft()),
    });
    window.open(this.router.serializeUrl(tree), '_blank', 'noopener');
    this.draft.update((draft) => ({ ...draft, search: '' }));
  }

  protected readonly listFailure = computed(() =>
    this.orders.status() === 'error' && !this.orders.loadMoreError()
      ? problemMessage(this.orders.error(), this.t('orderTracking.list.loadFailed'))
      : null,
  );

  /** The orders the list shows, as the Excel — the same filter, one row per piece. */
  protected readonly exportFn = () => {
    const f = this.draft();
    return this.api.exportTrackedOrders({
      Statuses: STATUSES_OF[this.view()],
      SearchTerm: f.search?.trim() || undefined,
      SearchIn: this.searchedIn(f.search),
      Channel: f.channel ?? undefined,
      Kind: f.orderKind ?? undefined,
      ProductKindId: f.productKindId ?? undefined,
      ProductGroupId: f.productGroupId ?? undefined,
      Fulfilment: f.fulfilment ?? undefined,
      ProductId: f.productId ?? undefined,
      StageId: f.stageId ? f.stageId : undefined,
      WithoutStage: f.stageId === 0 ? true : undefined,
      UrgentOnly: f.urgentOnly || undefined,
      City: f.city ?? undefined,
      District: f.district ?? undefined,
      Format: 'Excel',
    });
  };

  protected readonly exportFileName = () => `siparisler-${format(new Date(), 'yyyy-MM-dd')}.xlsx`;

  /** What a row says about its pieces in one line: the first piece's name and letters, and how many more. */
  protected lineSummary(order: TrackedOrderListItemDto): string {
    const first = order.lines[0];
    if (!first) return '';
    const more = order.lines.length > 1 ? ` +${order.lines.length - 1}` : '';
    return `${first.productName}${first.quantity > 1 ? ` ×${first.quantity}` : ''}${more}`;
  }

  /** The line's chosen values in a row: figure, size, chain, plating — what the eye checks against the picture. */
  protected attributesOf(line: TrackedOrderListItemDto['lines'][number] | undefined): string {
    return line
      ? [line.figure, line.size, line.chainType, line.plating, line.stoneStyle]
          .filter((value): value is string => !!value)
          .join(' · ')
      : '';
  }

  /** The stage the order waits on: the least advanced of its pieces. */
  protected stageOf(order: TrackedOrderListItemDto): { label: string; ready: boolean } | null {
    if (order.status !== 'Open' || order.lines.length === 0) return null;
    if (order.lines.every((line) => line.isReadyToShip))
      return { label: order.lines[0].stageName ?? '', ready: true };
    const waiting = order.lines.find((line) => !line.isReadyToShip);
    return {
      label: waiting?.stageName ?? this.t('orderTracking.list.withoutStage'),
      ready: false,
    };
  }

  private fromAddress(): {
    view: View;
    filters: Filters;
    searchIn: OrderSearchScope;
    order: number | null;
  } {
    const query = this.route.snapshot.queryParamMap;
    const number = (key: string) => {
      const value = Number(query.get(key));
      return query.has(key) && Number.isInteger(value) ? value : null;
    };
    const view = query.get('view') as View | null;
    return {
      view: view && VIEWS.includes(view) ? view : 'open',
      filters: {
        search: query.get('q') ?? '',
        channel: (query.get('channel') as OrderChannel | null) ?? null,
        orderKind: (query.get('orderKind') as OrderKind | null) ?? null,
        productKindId: number('kind'),
        productGroupId: number('group'),
        fulfilment: (query.get('fulfilment') as CatalogFulfilment | null) ?? null,
        productId: number('product'),
        stageId: number('stage'),
        urgentOnly: query.get('urgent') === '1' ? true : null,
        city: query.get('city'),
        district: query.get('district'),
      },
      searchIn: SEARCH_SCOPES.includes(query.get('in') as OrderSearchScope)
        ? (query.get('in') as OrderSearchScope)
        : 'Everywhere',
      order: number('order') || null,
    };
  }

  private toAddress(view: View, f: Partial<Filters>): Record<string, string | number | null> {
    return {
      view: view === 'open' ? null : view,
      q: f.search?.trim() || null,
      channel: f.channel ?? null,
      orderKind: f.orderKind ?? null,
      kind: f.productKindId ?? null,
      group: f.productGroupId ?? null,
      fulfilment: f.fulfilment ?? null,
      product: f.productId ?? null,
      stage: f.stageId ?? null,
      urgent: f.urgentOnly ? 1 : null,
      city: f.city ?? null,
      district: f.district ?? null,
      in: f.search?.trim() ? (this.searchedIn(f.search) ?? null) : null,
    };
  }
}
