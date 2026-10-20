import { CurrencyPipe, DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, effect, inject, signal } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { form, maxLength } from '@angular/forms/signals';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import type {
  CatalogFulfilment,
  GetTrackedOrdersParams,
  OrderChannel,
  PaginatedListOfTrackedOrderListItemDto,
  TrackedOrderListItemDto,
  TrackedOrderStatus,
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
import { EmptyState, FilterPanel, InfiniteScrollFooter, LoadError, PageHeader } from '@shared/ui';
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
import { OrderArrivals } from '../order-arrivals';
import { FULFILMENTS, labelled, ORDER_CHANNELS, statusSeverity } from '../order-labels';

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
  productKindId: number | null;
  productGroupId: number | null;
  fulfilment: CatalogFulfilment | null;
  /** A stage's id, or 0 for "no stage given yet". */
  stageId: number | null;
  /** True or nothing: an unset switch is no filter, and the badge must not count it. */
  urgentOnly: true | null;
}

/** Past this many days in the shop an order is late — the sheet's "sevk gecikme" turned red. */
const LATE_AFTER_DAYS = 3;

/**
 * Every order of the shop, both channels, in one list: the panel's front page, kept open at the counter.
 *
 * <p><b>Found by the letters on a piece.</b> The search box takes "N K C", "NKC" or "n,k,c" alike, a name
 * with or without its marks, a phone, an order number — the server folds them one way
 * (`OrderSearchText`).</p>
 *
 * <p><b>Every filter is in the address</b>, so Enter in the search box sends the search to a tab of its own
 * and this list lets go of it — the shop's Alt+Tab between its main list and a lookup.</p>
 *
 * <p><b>New orders ring.</b> A web order the sync takes in, or one a colleague types, refreshes the list
 * and — when the switch is on — plays the till's "cıng" ({@link OrderArrivals}).</p>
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
    FilterPanel,
    FormsModule,
    IconField,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputIcon,
    InputText,
    LoadError,
    NgTemplateOutlet,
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
  ],
  providers: [TableState, OrderArrivals],
  templateUrl: './order-list.html',
})
export class OrderList {
  private readonly api = inject(OrderTrackingService);
  protected readonly router = inject(Router);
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
  protected readonly stageOptions = computed(() => [
    { id: 0, name: this.t('orderTracking.list.withoutStage') },
    ...(this.setup()?.stages ?? []).filter((stage) => stage.isActive),
  ]);
  protected readonly channelOptions = computed(() => labelled(ORDER_CHANNELS, 'channel', this.t));
  protected readonly fulfilmentOptions = computed(() =>
    labelled(FULFILMENTS, 'fulfilment', this.t),
  );
  protected readonly viewOptions = computed(() =>
    VIEWS.map((value) => ({ value, label: this.t(`orderTracking.list.view.${value}`) })),
  );

  // ── the question, read from and written back to the address ──────────────

  private static noFilters(): Filters {
    return {
      search: '',
      channel: null,
      productKindId: null,
      productGroupId: null,
      fulfilment: null,
      stageId: null,
      urgentOnly: null,
    };
  }

  /** The tab — asked at once, kept out of the debounced filters and out of "clear", as a period is. */
  protected readonly view = signal<View>(this.fromAddress().view);

  private readonly draft = signal<Filters>(this.fromAddress().filters);

  protected readonly filterForm = form(this.draft, (path) => maxLength(path.search, 100));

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
          Channel: f.channel ?? undefined,
          ProductKindId: f.productKindId ?? undefined,
          ProductGroupId: f.productGroupId ?? undefined,
          Fulfilment: f.fulfilment ?? undefined,
          StageId: f.stageId ? f.stageId : undefined,
          WithoutStage: f.stageId === 0 ? true : undefined,
          UrgentOnly: f.urgentOnly || undefined,
        }),
        // Suppressed: the list draws its own failure, with a retry.
        fetch: (params) => this.api.getTrackedOrders(params, suppressErrors()),
      });

    // The address follows the question, so a second tab — or a link sent to a colleague — opens the same.
    effect(() => {
      const queryParams = this.toAddress(
        this.view(),
        this.orders.appliedCriteria() as Criteria<Filters>,
      );
      void this.router.navigate([], { queryParams, replaceUrl: true });
    });

    // A new order: the list is asked again — from the top on a phone, where new orders are.
    this.arrivals.arrived$.pipe(takeUntilDestroyed()).subscribe(() => this.orders.refresh());
  }

  protected setUrgentOnly(on: boolean): void {
    this.draft.update((draft) => ({ ...draft, urgentOnly: on ? true : null }));
  }

  /** A group belongs to one kind: picking another kind lets go of a group of the old one. */
  protected onKindChange(kindId: number | null): void {
    this.draft.update((draft) => ({
      ...draft,
      productKindId: kindId,
      productGroupId:
        kindId !== null &&
        !this.setup()
          ?.kinds.find((kind) => kind.id === kindId)
          ?.groups.some((group) => group.id === draft.productGroupId)
          ? null
          : draft.productGroupId,
    }));
  }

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
      Channel: f.channel ?? undefined,
      ProductKindId: f.productKindId ?? undefined,
      ProductGroupId: f.productGroupId ?? undefined,
      Fulfilment: f.fulfilment ?? undefined,
      StageId: f.stageId ? f.stageId : undefined,
      WithoutStage: f.stageId === 0 ? true : undefined,
      UrgentOnly: f.urgentOnly || undefined,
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

  private fromAddress(): { view: View; filters: Filters } {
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
        productKindId: number('kind'),
        productGroupId: number('group'),
        fulfilment: (query.get('fulfilment') as CatalogFulfilment | null) ?? null,
        stageId: number('stage'),
        urgentOnly: query.get('urgent') === '1' ? true : null,
      },
    };
  }

  private toAddress(view: View, f: Partial<Filters>): Record<string, string | number | null> {
    return {
      view: view === 'open' ? null : view,
      q: f.search?.trim() || null,
      channel: f.channel ?? null,
      kind: f.productKindId ?? null,
      group: f.productGroupId ?? null,
      fulfilment: f.fulfilment ?? null,
      stage: f.stageId ?? null,
      urgent: f.urgentOnly ? 1 : null,
    };
  }
}
