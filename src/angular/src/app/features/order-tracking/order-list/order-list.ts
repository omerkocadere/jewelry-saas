import { CurrencyPipe, DatePipe, Location, NgTemplateOutlet } from '@angular/common';
import {
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { disabled, form, maxLength } from '@angular/forms/signals';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import type {
  CallFilter,
  CarrierStep,
  CatalogFulfilment,
  ExportTrackedOrdersParams,
  GetTrackedOrdersParams,
  LineField,
  OrderChannel,
  OrderDate,
  OrderKind,
  OrderPaymentMethod,
  OrderPaymentStatus,
  OrderSearchScope,
  PaginatedListOfTrackedOrderListItemDto,
  TrackedOrderListItemDto,
  TrackedOrderStatus,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { OrderArrivals } from '@core/services/order-arrivals';
import { OrderCallBackAlerts } from '@core/services/order-call-back-alerts';
import { OrderConflictAlerts } from '@core/services/order-conflict-alerts';
import { OrderDuplicateAlerts } from '@core/services/order-duplicate-alerts';
import { NavigationStore, SessionStore } from '@core/state';
import {
  InfiniteScroll,
  runBusy,
  TableState,
  TableStateDirective,
  ToastHelper,
  ViewportFit,
  type Criteria,
} from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { PhonePipe } from '@shared/phone';
import { isRecordId } from '@shared/routing/record-id';
import {
  ColumnPicker,
  EmptyState,
  Explain,
  FilterPanel,
  InfiniteScrollFooter,
  injectColumnChoice,
  LoadError,
  PageHeader,
  UserName,
} from '@shared/ui';
import { datePresetOptions, presetWindow } from '@shared/utils/date-presets';
import { formatDay, parseDay } from '@shared/utils/date-range';
import { labelledOptions } from '@shared/utils/labelled-options';
import { format } from 'date-fns';
import { auditTime, lastValueFrom, merge } from 'rxjs';
import type { SortMeta } from 'primeng/api';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Checkbox } from 'primeng/checkbox';
import { DatePicker } from 'primeng/datepicker';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Paginator } from 'primeng/paginator';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { CustomerDrawer } from '../customer-drawer/customer-drawer';
import { CallBackDay } from '../call-back-day';
import { DatePresets } from '../date-presets';
import { OrderCountChip } from '../order-count-chip';
import { DuplicateIcon, fromDuplicateIcon } from '../duplicate-icon';
import { filterOptions, groupedChoices, listedOptions } from '../note-choices';
import { OrderDetail } from '../order-detail/order-detail';
import {
  CALL_FILTERS,
  conflictIsUrgent,
  dhlConflictIsUrgent,
  FULFILMENTS,
  kindSeverity,
  ORDER_CHANNELS,
  ORDER_KINDS,
  ORDER_MARK_PT,
  ORDER_PAYMENT_STATUSES,
  ORDER_STATUSES,
  PAYMENT_METHODS,
  READ_ORDER,
  stageTag,
  statusSeverity,
} from '../order-labels';
import {
  CARRIER_STEPS,
  CARRIER_TAG_PT,
  carrierDay,
  carrierSentence,
  carrierStepSeverity,
  carrierStepsFromAddress,
  carrierStepsLabel,
} from '../dhl-labels';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { injectPlaceOptions } from '../place-options';
import { keepTicks, PIECE_GROUP, pieceRows, sortOfOrders, type PieceRow } from './piece-rows';
import { OrderProductFilter } from './product-filter/product-filter';
import { letterCount, MIN_LETTERS } from './search-letters';

/** The order-day periods the list offers, beside "Tümü" — the Faturalar list's. */
const PERIODS = ['today', 'week', 'month', 'custom'] as const;
type Period = (typeof PERIODS)[number];

/**
 * The days a period can read, in the order the dropdown offers them: the two the tenant knows (the order's, the
 * parcel's), then the panel's own. The order day is the default, and stays out of the address.
 */
const DATES: readonly OrderDate[] = ['Ordered', 'Shipped', 'SpecialShipDate', 'Added', 'LastActivity'];

/**
 * The desk table's columns that can be hidden, in its order. The number, the customer, the parcel and the piece always
 * show: the parcel's cell carries what must never be hidden — the payment awaited, the days waited, the ship-after day
 * and the notes.
 */
const OPTIONAL_COLUMNS = ['orderedAt', 'created', 'stage', 'lastActivity', 'total'] as const;
type OptionalColumn = (typeof OPTIONAL_COLUMNS)[number];

/**
 * A first visit's columns. "Oluşturulma" is offered but off: for an order typed on time it is the order day again, and
 * for the tenant's imported history it is the import day.
 */
const DEFAULT_COLUMNS: readonly OptionalColumn[] = ['orderedAt', 'stage', 'lastActivity', 'total'];

/** The desk table's columns that always show: the tick, the number, the customer, the parcel and the piece. */
const FIXED_COLUMN_COUNT = 5;

/**
 * What a phone sorts by, in the order its choice lists them. The desk sorts by clicking a column's head; a phone has no
 * heads, so it picks one of these — the columns its rows show, each way round. The first is the list's own order.
 */
const PHONE_SORTS = {
  orderedAtDesc: { field: 'orderedAt', order: -1 },
  orderedAtAsc: { field: 'orderedAt', order: 1 },
  customerNameAsc: { field: 'customerName', order: 1 },
  customerNameDesc: { field: 'customerName', order: -1 },
  lastActivityAtDesc: { field: 'lastActivityAt', order: -1 },
} as const satisfies Record<string, SortMeta>;
type PhoneSort = keyof typeof PHONE_SORTS;
const PHONE_SORT_KEYS = Object.keys(PHONE_SORTS) as PhoneSort[];

/** What the filter panel holds — every one of it in the address, so a search opens in a second tab as it is. */
interface Filters {
  search: string;
  /** The order's own state — what the panel holds of it. None by default: the list opens on every order, so a name typed is always found. */
  status: TrackedOrderStatus | null;
  /**
   * Where DHL says the parcel is, several at once ("who do I call today": not delivered and coming back). A box of its own
   * beside the status, shown while the tenant's DHL switch is on: DHL's step and the order's status are two questions,
   * asked together as both. Empty is no filter.
   */
  carrierSteps: CarrierStep[];
  /**
   * The order day: today, this week, this month or a range of days — a filter like the others (the list has no
   * tabs any more). Null is "Tümü", so the badge counts only a period actually chosen.
   */
  period: Period | null;
  /** The range's two ends, while the period is "Aralık". */
  from: Date | null;
  to: Date | null;
  /**
   * Which day the period reads, while one is chosen: the day the parcel went, the day the order came into the panel, or
   * its latest step. Null is the order day, so the badge counts only another day actually chosen.
   */
  dateOf: Exclude<OrderDate, 'Ordered'> | null;
  channel: OrderChannel | null;
  /** How the order came to be — a new sale, a resend after a return, a repair — not the product's kind (`productKindId`). */
  orderKind: OrderKind | null;
  productKindId: number | null;
  productGroupId: number | null;
  fulfilment: CatalogFulfilment | null;
  productId: number | null;
  /** The piece's chain type, length or ring size, and a figure — the web shop's values, in any spacing or case. */
  chainType: string | null;
  size: string | null;
  figure: string | null;
  /** One of a piece's platings — a web-shop value, or one of the tenant's own list — in any spacing or case. */
  plating: string | null;
  /**
   * The stages a piece may stand at — any one of them — by id, 0 among them for "no stage given yet". Empty is no filter,
   * which is also what the box's own clear writes, so the badge does not count it.
   */
  stageIds: number[];
  /** True or nothing: an unset switch is no filter, and the badge must not count it. */
  urgentOnly: true | null;
  /** One customer's orders — "N. sipariş" or the drawer's return warning tapped. Not a box in the panel. */
  customerKey: string | null;
  paymentMethod: OrderPaymentMethod | null;
  /** Whether a WhatsApp order's money is in; with "Havale/EFT", "Bekleniyor" is "havale bekleniyor". */
  paymentStatus: OrderPaymentStatus | null;
  /** One of the tenant's ready-made payment notes — picked, never typed, so matched exactly. */
  paymentNote: string | null;
  /**
   * One of the tenant's ready-made order notes — picked, never typed. The note is free text, so the server finds the
   * words as a line of an order's note, not a link to the list.
   */
  orderNote: string | null;
  /** The reason cancelled orders were cancelled for — one of the tenant's list, or ikas's own; picked, so matched exactly. */
  cancelReason: string | null;
  /** "Güncellenenler": orders marked updated after they were taken. */
  updatedOnly: true | null;
  /** "Arama": the orders to call (every one holding a day, or the ones whose day has come), or the ones called. */
  call: CallFilter | null;
  /** "Mükerrerler": orders that may be the same purchase taken twice. True or nothing, like the urgent switch. */
  duplicatesOnly: true | null;
  /** "Çakışmalar": the web orders cancelled or returned here that ikas has not closed. True or nothing. */
  conflictsOnly: true | null;
  /** "DHL çakışmaları": the cancelled orders that still hold a parcel of DHL's — another list than ikas's. True or nothing. */
  dhlConflictsOnly: true | null;
  /** The parcel's province and district — the sheet's "ALICI İL" and "ALICI İLÇE". */
  city: string | null;
  district: string | null;
}

/**
 * Where the search box looks; "Everywhere" is the box's default and stays out of the address. "Harflerle" sits beside
 * what is written, the other way of reading it: its letters in any order.
 */
const SEARCH_SCOPES: readonly OrderSearchScope[] = [
  'Everywhere',
  'Personalization',
  'Letters',
  'Customer',
  'Phone',
  'Number',
];

/** What the list asks of its search box: the term, and where it looks — none for everywhere. */
interface Search {
  term: string | undefined;
  scope: OrderSearchScope | undefined;
}

/** No search: the whole list, as an empty box asks it. */
const NO_SEARCH: Search = { term: undefined, scope: undefined };

/** The filters as the table asks them: the search as asked, its term and where it looks one value. */
type Asked = Omit<Filters, 'search'> & { search: Search | null };

/** Past this many days in the tenant's hands an order is late — the sheet's "sevk gecikme" turned red. */
const LATE_AFTER_DAYS = 3;

/** How long the list gathers new orders before asking again, so a burst of them is one request. */
const ARRIVAL_REFRESH_MS = 1_000;

/**
 * Every order of the tenant, both channels, in one list: the panel's front page, kept open at the counter.
 *
 * <p><b>Found by the letters on a piece.</b> The search box takes "N K C", "NKC" or "n,k,c" alike, a name
 * with or without its marks, a phone, an order number — the server folds them one way
 * (`OrderSearchText`). Never by a product's name or a place: the kind, group, product, province and
 * district filters find those, and the letters are looked for on the piece they chose. While something
 * is typed, a choice under the panel says where the box looks — and narrows it: "nkc" in what is
 * written only, so Cüneyt Dinkçi stops answering.</p>
 *
 * <p><b>Every filter is in the address</b>, so Enter in the search box sends the search to a tab of its own
 * and this list lets go of it — the tenant's Alt+Tab between its main list and a lookup.</p>
 *
 * <p><b>New and changed orders refresh the list.</b> A web order the sync takes in, or one a colleague types, is asked
 * for again here — and so is one ikas or a colleague changed. The till's "cıng" is not this page's: {@link OrderArrivals} plays it wherever the site is open.</p>
 *
 * <p><b>An order opens over the list</b>, in a drawer ({@link OrderDetail}): the filters and the place in
 * the list stay put while the tenant goes from one order to the next. A row's number is also a link —
 * `?order=` — so a second tab or a link sent to a colleague opens the list on that order. So does Back from the
 * order's edit page: "Güncelle" writes the order onto the entry it leaves ({@link leaveForEdit}).</p>
 *
 * <p>Two lines an order on a phone, the picture first; a table on a desk.</p>
 */
@Component({
  selector: 'app-order-list',
  imports: [
    ButtonDirective,
    CallBackDay,
    OrderCountChip,
    Card,
    Checkbox,
    ColumnPicker,
    CurrencyPipe,
    DatePicker,
    DatePipe,
    DatePresets,
    DuplicateIcon,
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
    Message,
    NgTemplateOutlet,
    OrderDetail,
    CustomerDrawer,
    OrderProductFilter,
    PageHeader,
    Paginator,
    PhonePipe,
    RouterLink,
    Select,
    SelectButton,
    SIGNAL_FORM,
    TableModule,
    TableStateDirective,
    Tag,
    ToggleSwitch,
    UserName,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './order-list.html',
  host: { class: 'block' },
})
export class OrderList {
  /** The end of what the page draws: the desk table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly api = inject(OrderTrackingService);
  private readonly router = inject(Router);
  private readonly location = inject(Location);
  private readonly route = inject(ActivatedRoute);
  protected readonly orders = inject(
    TableState<TrackedOrderListItemDto, PaginatedListOfTrackedOrderListItemDto>,
  );
  protected readonly arrivals = inject(OrderArrivals);
  private readonly duplicateAlerts = inject(OrderDuplicateAlerts);
  private readonly callBackAlerts = inject(OrderCallBackAlerts);
  private readonly conflictAlerts = inject(OrderConflictAlerts);

  /** The list shows the calls due now: the line over it is pressed. */
  protected readonly callBackDueOn = computed(() => this.filterForm.call().value() === 'Due');

  /** The orders whose call-back day has come, counted over the whole tenant — the line over the list. */
  protected readonly callBackDueCount = this.callBackAlerts.count;

  /** The list shows the possible duplicates: their chip is pressed. */
  protected readonly duplicatesOn = computed(
    () => this.filterForm.duplicatesOnly().value() === true,
  );

  /** The orders that may duplicate another, counted over the whole tenant — the chip over the list. */
  protected readonly duplicateCount = this.duplicateAlerts.count;

  /** The list shows the conflicts: their chip is pressed. */
  protected readonly conflictsOn = computed(() => this.filterForm.conflictsOnly().value() === true);

  /** The orders cancelled here whose parcel ikas has sent, counted over the whole tenant — the chip over the list. */
  protected readonly conflictCount = this.conflictAlerts.count;

  /** The list shows the DHL conflicts: their chip is pressed. */
  protected readonly dhlConflictsOn = computed(
    () => this.filterForm.dhlConflictsOnly().value() === true,
  );

  /** The cancelled orders that still hold a parcel of DHL's, counted over the whole tenant — the chip over the list. */
  protected readonly dhlConflictCount = this.conflictAlerts.dhlCount;
  private readonly toast = inject(ToastHelper);
  protected readonly nav = inject(NavigationStore);
  protected readonly isOwner = inject(SessionStore).isTenantAdmin;
  protected readonly t = injectT();

  protected readonly lateAfterDays = LATE_AFTER_DAYS;
  protected readonly statusSeverity = statusSeverity;
  protected readonly kindSeverity = kindSeverity;
  protected readonly carrierStepSeverity = carrierStepSeverity;
  protected readonly carrierSentence = carrierSentence;
  protected readonly carrierDay = carrierDay;
  protected readonly carrierTagPt = CARRIER_TAG_PT;
  protected readonly markPt = ORDER_MARK_PT;
  protected readonly stageTag = stageTag;
  protected readonly conflictIsUrgent = conflictIsUrgent;
  protected readonly dhlConflictIsUrgent = dhlConflictIsUrgent;

  // ── what the filters choose from ─────────────────────────────────────────

  private readonly setup = inject(OrderTrackingLookups).setup;

  /** ikas refused the store's connection: the web orders have stopped coming until it is connected again. */
  protected readonly connectionRefused = computed(() => !!this.setup()?.status.connectionRefusedAt);

  protected readonly kindOptions = computed(() => this.setup()?.kinds ?? []);
  protected readonly groupOptions = computed(() => {
    const kindId = this.draft().productKindId;
    return (this.setup()?.kinds ?? [])
      .filter((kind) => kindId === null || kind.id === kindId)
      .flatMap((kind) => kind.groups);
  });
  /** Whether the tenant has set up any group at all — an empty group list then says why it is empty. */
  protected readonly anyGroup = computed(() =>
    (this.setup()?.kinds ?? []).some((kind) => kind.groups.length > 0),
  );
  protected readonly anyStage = computed(() =>
    (this.setup()?.stages ?? []).some((stage) => stage.isActive),
  );
  /** Every stage, for the drawer's piece-by-piece picker. */
  protected readonly stages = computed(() => this.setup()?.stages ?? []);
  /** The tenant's ready-made notes, for the drawer's note boxes. */
  protected readonly noteChoices = computed(() => this.setup()?.choices);
  /** How many days apart "Mükerrerler" looks — the tenant's own number, named in its "?". */
  protected readonly duplicateWindowDays = computed(() => this.noteChoices()?.duplicateWindowDays);
  /** The headings the two filters over a list an order is picked from put the entries in use and the ones turned off under. */
  private readonly choiceGroupLabels = computed(() => ({
    open: this.t('orderTracking.list.choiceGroup.open'),
    retired: this.t('orderTracking.list.choiceGroup.retired'),
  }));
  /** The payment-note filter's choices: the tenant's notes alphabetical, the ones turned off under a heading — and the one in the address, kept. */
  private readonly paymentNoteChoices = computed(() =>
    groupedChoices(
      this.noteChoices()?.paymentNotes,
      [],
      this.draft().paymentNote,
      this.choiceGroupLabels(),
    ),
  );
  protected readonly paymentNoteOptions = computed(() => this.paymentNoteChoices().options);
  protected readonly paymentNoteGrouped = computed(() => this.paymentNoteChoices().grouped);
  /** The order-note filter's choices: the tenant's ready-made order notes, alphabetical — and the one in the address, kept. */
  protected readonly orderNoteOptions = computed(() =>
    listedOptions(this.noteChoices()?.orderNoteChoices ?? [], this.draft().orderNote),
  );
  /**
   * The cancel-reason filter's choices: the tenant's reasons in use alphabetical beside the system's own ("ikas'ta iptal
   * edildi") — an order may hold those though nobody can pick them — then the reasons turned off under a heading, and the
   * one in the address, kept.
   */
  private readonly cancelReasonChoices = computed(() =>
    groupedChoices(
      this.noteChoices()?.cancelReasons,
      this.setup()?.systemCancelReasons ?? [],
      this.draft().cancelReason,
      this.choiceGroupLabels(),
    ),
  );
  protected readonly cancelReasonOptions = computed(() => this.cancelReasonChoices().options);
  protected readonly cancelReasonGrouped = computed(() => this.cancelReasonChoices().grouped);
  /** The product the list is narrowed to — its own signal, so the rest of the draft changing does not change it. */
  private readonly pickedProductId = computed(() => this.draft().productId);

  /**
   * The chain, size, figure and plating filters' values: the web shop's own — the tenant's own list for a plating the
   * web shop does not sell — the picked product's alone when one is picked. Asked again when the product changes, and
   * only then: a resource asks again for every new params object, and a letter typed in the search box would
   * otherwise empty the four boxes while the same lists came again.
   * Suppressed: a list that did not come is four empty boxes, not a failure of the list.
   */
  private readonly lineChoicesResource = rxResource({
    params: () => ({ ProductId: this.pickedProductId() ?? undefined }),
    stream: ({ params }) => this.api.getOrderLineChoices(params, suppressErrors()),
  });
  private readonly lineChoices = valueOr(this.lineChoicesResource, null);
  protected readonly chainTypeOptions = computed(() =>
    filterOptions(this.lineChoices()?.chainTypes ?? [], this.draft().chainType),
  );
  protected readonly sizeOptions = computed(() =>
    filterOptions(this.lineChoices()?.sizes ?? [], this.draft().size),
  );
  protected readonly figureOptions = computed(() =>
    filterOptions(this.lineChoices()?.figures ?? [], this.draft().figure),
  );
  protected readonly platingOptions = computed(() =>
    filterOptions(this.lineChoices()?.platings ?? [], this.draft().plating),
  );
  /** The four boxes, each read under its column's name. */
  protected readonly pieceFilters = [
    { key: 'chainType', field: 'ChainType', options: this.chainTypeOptions },
    { key: 'size', field: 'Size', options: this.sizeOptions },
    { key: 'figure', field: 'Figure', options: this.figureOptions },
    { key: 'plating', field: 'Plating', options: this.platingOptions },
  ] as const satisfies readonly { key: keyof Filters; field: LineField; options: unknown }[];
  /** The stages a piece can be moved to: "no stage yet" and the ones in use — the bar under the list reads these. */
  protected readonly stageOptions = computed(() => [
    { id: 0, name: this.t('orderTracking.list.withoutStage') },
    ...(this.setup()?.stages ?? []).filter((stage) => stage.isActive),
  ]);
  /** Whether any stage is out of use — the filter then has old ones to offer, and the switch that shows them. */
  protected readonly hasRetiredStages = computed(() =>
    (this.setup()?.stages ?? []).some((stage) => !stage.isActive),
  );
  /** The filter's own "Eski aşamaları da göster" switch: a way of looking, never part of the question asked. */
  protected readonly retiredStagesAsked = signal(false);
  /** The filter holds a stage out of use — from a link, or picked while the old ones were shown. */
  protected readonly holdsRetiredStage = computed(() => {
    const retired = new Set(
      (this.setup()?.stages ?? []).filter((stage) => !stage.isActive).map((stage) => stage.id),
    );
    return this.draft().stageIds.some((id) => retired.has(id));
  });
  /**
   * Whether the old stages are in the box: when asked for, and while the filter holds one — a pick must stay in sight,
   * or the box would say a count it cannot show.
   */
  protected readonly stagesGrouped = computed(
    () => this.hasRetiredStages() && (this.retiredStagesAsked() || this.holdsRetiredStage()),
  );
  /**
   * The stage filter's choices: the ones in use, and — once asked for — the stages no longer in use under a heading of
   * their own. Pieces still stand on those, so they stay findable; they are only out of the way until wanted, since a
   * tenant adding stages every day soon has hundreds.
   */
  protected readonly stageFilterOptions = computed(() =>
    this.stagesGrouped()
      ? [
          { label: this.t('orderTracking.list.stageGroup.open'), items: this.stageOptions() },
          {
            label: this.t('orderTracking.list.stageGroup.retired'),
            items: (this.setup()?.stages ?? []).filter((stage) => !stage.isActive),
          },
        ]
      : this.stageOptions(),
  );

  /**
   * What the closed stage box says of the stages picked: the one's name, else how many — the names joined would be cut
   * off by the box's edge on a phone, and say less than the count does.
   */
  protected stagesLabel(ids: readonly number[]): string {
    if (ids.length === 1) {
      const name =
        ids[0] === 0
          ? this.t('orderTracking.list.withoutStage')
          : this.stages().find((stage) => stage.id === ids[0])?.name;
      if (name) return name;
    }
    return this.t('orderTracking.list.stagesPicked', { count: ids.length });
  }
  protected readonly channelOptions = computed(() =>
    labelledOptions(this.t, ORDER_CHANNELS, 'orderTracking.channel'),
  );
  protected readonly orderKindOptions = computed(() =>
    labelledOptions(this.t, ORDER_KINDS, 'orderTracking.kind'),
  );
  protected readonly fulfilmentOptions = computed(() =>
    labelledOptions(this.t, FULFILMENTS, 'orderTracking.fulfilment'),
  );
  /** Where the box can look — the choice under the panel while something is typed. */
  protected readonly scopeOptions = computed(() =>
    labelledOptions(this.t, SEARCH_SCOPES, 'orderTracking.list.searchIn'),
  );

  private readonly places = injectPlaceOptions(() => this.draft().city);
  protected readonly cityOptions = this.places.cities;
  protected readonly districtOptions = this.places.districts;

  /** The tenant reads DHL's export: the header leads to "Kargolar", where it is uploaded and its waiting parcels tied, and the DHL box is drawn. */
  protected readonly dhlOn = computed(() => !!this.setup()?.dhl.on);
  /** The tenant's DHL switch is known to be off — a setup not read yet is not "off", so a link keeps what it says. */
  private readonly dhlOff = computed(() => this.setup()?.dhl.on === false);

  /**
   * The steps the list asks: those left in the address or the draft rest while the switch is off, so the list is never
   * filtered by a box that is not there to show or clear them.
   */
  private readonly shownSteps = computed(() => (this.dhlOff() ? [] : this.draft().carrierSteps));

  protected readonly statusOptions = computed(() =>
    labelledOptions(this.t, ORDER_STATUSES, 'orderTracking.status'),
  );
  protected readonly stepOptions = computed(() =>
    labelledOptions(this.t, CARRIER_STEPS, 'orderTracking.carrierStep'),
  );

  protected stepsLabel(steps: readonly CarrierStep[]): string {
    return carrierStepsLabel(this.t, steps);
  }
  protected readonly callOptions = computed(() =>
    labelledOptions(this.t, CALL_FILTERS, 'orderTracking.callFilter'),
  );
  protected readonly paymentOptions = computed(() =>
    labelledOptions(this.t, PAYMENT_METHODS, 'orderTracking.payment'),
  );
  protected readonly paymentStatusOptions = computed(() =>
    labelledOptions(this.t, ORDER_PAYMENT_STATUSES, 'orderTracking.paymentStatus'),
  );
  protected readonly periodOptions = computed(() =>
    datePresetOptions(['all', ...PERIODS] as const, this.t),
  );
  protected readonly dateOfOptions = computed(() =>
    labelledOptions(this.t, DATES, 'orderTracking.list.dateOf'),
  );

  // ── the desk table's columns ─────────────────────────────────────────────

  private readonly columnOptions = computed(() =>
    OPTIONAL_COLUMNS.map((key) => ({ key, label: this.t(`orderTracking.list.column.${key}`) })),
  );
  protected readonly columns = injectColumnChoice({
    storageKey: 'ks-order-cols',
    defaults: DEFAULT_COLUMNS,
    options: this.columnOptions,
  });
  protected shows(column: OptionalColumn): boolean {
    return this.columns.shown().has(column);
  }
  protected readonly colspan = computed(() => FIXED_COLUMN_COUNT + this.columns.shown().size);

  // ── the question, read from and written back to the address ──────────────

  private static noFilters(): Filters {
    return {
      search: '',
      status: null,
      carrierSteps: [],
      period: null,
      from: null,
      to: null,
      dateOf: null,
      channel: null,
      orderKind: null,
      productKindId: null,
      productGroupId: null,
      fulfilment: null,
      productId: null,
      chainType: null,
      size: null,
      figure: null,
      plating: null,
      stageIds: [],
      urgentOnly: null,
      call: null,
      updatedOnly: null,
      duplicatesOnly: null,
      conflictsOnly: null,
      dhlConflictsOnly: null,
      customerKey: null,
      paymentMethod: null,
      paymentStatus: null,
      paymentNote: null,
      orderNote: null,
      cancelReason: null,
      city: null,
      district: null,
    };
  }

  private readonly draft = signal<Filters>(this.fromAddress().filters);

  /**
   * Where the box looks — part of the search, not a filter of its own: it rides with the term in the one search value
   * the table asks ({@link criteria}), so it is never counted on the badge apart from it nor cleared, and a pick is
   * asked at once.
   */
  protected readonly searchIn = signal<OrderSearchScope>(this.fromAddress().searchIn);

  /**
   * The search the list asks. By letters, a term of fewer than {@link MIN_LETTERS} is not asked — the server refuses
   * it: the search before it is held, as a box too short holds it on every other list, and the line under the box says
   * what is missing ({@link lettersMissing}). An address that opens on one letter opens on the whole list.
   */
  private readonly askedSearch = linkedSignal<Search, Search>({
    source: () => this.searchOf(this.draft().search),
    computation: (search, previous) =>
      this.tooFewLetters(search) ? (previous?.value ?? NO_SEARCH) : search,
    equal: (a, b) => a.term === b.term && a.scope === b.scope,
  });

  /**
   * What the table asks: the filters as set, and the search as asked — its term and where it looks one value, so the
   * two are debounced together, counted as one filter and held together. Held here, before the table's criteria, a
   * letter taken away by letters changes nothing downstream: the rows, the pieces ticked and the address all stay on
   * what was asked.
   */
  private readonly criteria = computed<Asked>(() => {
    const asked = this.askedSearch();
    return {
      ...this.draft(),
      carrierSteps: this.shownSteps(),
      search: asked.term?.trim() ? asked : null,
    };
  });

  protected readonly minLetters = MIN_LETTERS;

  /** By letters, a term typed with fewer than two: nothing is asked until the next one comes. */
  protected readonly lettersMissing = computed(() =>
    this.tooFewLetters(this.searchOf(this.draft().search)),
  );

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
      this.reloadOrders();
    }
  }

  protected onOrderSaved(): void {
    this.orderChanged = true;
  }

  /**
   * "Güncelle" leaves the list for the order's edit page, whose way back is history — and the entry the drawer sits on
   * says nothing of the order, so Back would land on a list with no drawer. The order is written onto that entry just
   * before the router leaves it; Back then opens the list on it, as a link does. Only the entry's address changes: the
   * state stays, both the router's stamp (what the page's back arrow asks) and the drawer's mark (what Back closes it by).
   */
  protected leaveForEdit(orderId: number): void {
    const address = this.router.parseUrl(this.router.url);
    address.queryParams = { ...address.queryParams, order: String(orderId) };
    const [path, query = ''] = this.router.serializeUrl(address).split('?');
    this.location.replaceState(path, query, this.location.getState());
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
    // A phone picking pieces opens nothing: a tap on a piece ticks it.
    if (this.selecting()) {
      event.preventDefault();
      return;
    }
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;
    event.preventDefault();
    this.openOrderId.set(orderId);
  }

  /** A desk row's click opens its order — but not a tap on its "Mükerrer olabilir" icon, which opens the icon's words. */
  protected openRow(event: MouseEvent, orderId: number): void {
    if (fromDuplicateIcon(event)) return;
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
        criteria: this.criteria,
        clear: () => this.draft.set(OrderList.noFilters()),
        // The newest number, the latest day and the biggest sum first — the name and the state keep A to Z.
        descendingFirst: ['number', 'orderedAt', 'created', 'lastActivityAt', 'total'],
        params: (f, page): GetTrackedOrdersParams => ({ ...page, ...this.question(f) }),
        // Suppressed: the list draws its own failure, with a retry.
        fetch: (params) => this.api.getTrackedOrders(params, suppressErrors()),
      });

    // The address follows the question, so a second tab — or a link sent to a colleague — opens the same.
    effect(() => {
      const queryParams = {
        ...this.toAddress(this.orders.appliedCriteria() as Criteria<Asked>),
        order: this.linkedOrder(),
      };
      void this.router.navigate([], { queryParams, replaceUrl: true });
    });

    // A new or changed order: the list is asked again — from the top on a phone, where new orders are. An import
    // publishes hundreds at once; the burst is one refresh, a second after it starts. The stream coming back after a gap
    // asks too: what happened meanwhile was announced to nobody.
    merge(this.arrivals.arrived$, this.arrivals.changed$, this.arrivals.resynced$)
      .pipe(auditTime(ARRIVAL_REFRESH_MS), takeUntilDestroyed())
      .subscribe(() => this.orders.refresh());
  }

  protected setUrgentOnly(on: boolean): void {
    this.draft.update((draft) => ({ ...draft, urgentOnly: on ? true : null }));
  }

  /** The customer drawer, over the list — or over the order drawer, when opened from it. */
  protected readonly openCustomerId = signal<number | null>(null);

  protected openCustomer(customerId: number, event: Event): void {
    event.stopPropagation();
    this.openCustomerId.set(customerId);
  }

  /** The order drawer's customer: back to their drawer when it is open under it, else their drawer over it. */
  protected onCustomerOpened(customerId: number): void {
    if (this.openCustomerId() === customerId) this.onOrderChange(null);
    else this.openCustomerId.set(customerId);
  }

  /**
   * An order tapped in the customer drawer opens over it. With an order drawer already open under it, that drawer shows
   * the order and the customer's steps aside: a drawer already open does not come forward, so the order would load
   * hidden behind the customer.
   */
  protected onCustomerOrderOpened(orderId: number): void {
    if (this.openOrderId() !== null) this.openCustomerId.set(null);
    this.openOrderId.set(orderId);
  }

  /** One customer's orders: from the customer drawer's "Siparişlerini listede gör", which closes so the list shows. */
  protected showCustomer(customerKey: string, event?: Event): void {
    event?.stopPropagation();
    // An order saved before customers had keys belongs to no customer.
    if (customerKey === '') return;
    this.draft.update((draft) => ({ ...draft, customerKey }));
    this.onOrderChange(null);
    this.openCustomerId.set(null);
  }

  /**
   * "Bu müşterinin siparişleri" let go of: every order again, as "Temizle" leaves the list — the customer came with the
   * filters they were reached by ("Mükerrerler" from the customers page), and those are not the list's own.
   */
  protected showAllOrders(): void {
    this.draft.set(OrderList.noFilters());
  }

  /** The chip over the list: the orders that may duplicate another, alone — what its number counted; pressed again, let go of. */
  protected toggleDuplicates(): void {
    this.draft.set({ ...OrderList.noFilters(), duplicatesOnly: this.duplicatesOn() ? null : true });
  }

  /** The chip over the list: the orders in conflict with ikas, alone — what its number counted; pressed again, let go of. */
  protected toggleConflicts(): void {
    this.draft.set({ ...OrderList.noFilters(), conflictsOnly: this.conflictsOn() ? null : true });
  }

  /** The chip over the list: the cancelled orders DHL still holds a parcel of, alone — what its number counted; pressed again, let go of. */
  protected toggleDhlConflicts(): void {
    this.draft.set({
      ...OrderList.noFilters(),
      dhlConflictsOnly: this.dhlConflictsOn() ? null : true,
    });
  }

  /**
   * The list asked again after this tab changed an order, and the call-backs and conflicts counted with it: a call, a
   * cancel or a reopen may take one off — or make one. Not the possible duplicates: the change comes back to this tab on
   * the notification stream, which says whether it may have moved them (`OrderDuplicateAlerts`).
   */
  protected reloadOrders(): void {
    this.orders.refresh();
    this.callBackAlerts.refresh();
    this.conflictAlerts.refresh();
  }

  protected setUpdatedOnly(on: boolean): void {
    this.draft.update((draft) => ({ ...draft, updatedOnly: on ? true : null }));
  }

  /** The line over the list: the calls to make now, alone — what its number counted; pressed again, let go of. */
  protected toggleCallBacksDue(): void {
    this.draft.set({ ...OrderList.noFilters(), call: this.callBackDueOn() ? null : 'Due' });
  }

  protected setDuplicatesOnly(on: boolean): void {
    this.draft.update((draft) => ({ ...draft, duplicatesOnly: on ? true : null }));
  }

  protected setConflictsOnly(on: boolean): void {
    this.draft.update((draft) => ({ ...draft, conflictsOnly: on ? true : null }));
  }

  protected setDhlConflictsOnly(on: boolean): void {
    this.draft.update((draft) => ({ ...draft, dhlConflictsOnly: on ? true : null }));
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

  /**
   * A period picked: "Tümü" is no period, and lets go of the day it read; leaving "Aralık" lets go of its two days —
   * one write, so one request.
   */
  protected onPeriodChange(preset: Period | 'all'): void {
    this.draft.update((draft) => ({
      ...draft,
      period: preset === 'all' ? null : preset,
      from: preset === 'custom' ? draft.from : null,
      to: preset === 'custom' ? draft.to : null,
      dateOf: preset === 'all' ? null : draft.dateOf,
    }));
  }

  protected onDateOfChange(dateOf: OrderDate): void {
    this.draft.update((draft) => ({ ...draft, dateOf: dateOf === 'Ordered' ? null : dateOf }));
  }

  /** Another province lets go of a district of the old one — one write, so one request. */
  protected onCityChange(city: string | null): void {
    this.draft.update((draft) => ({
      ...draft,
      city,
      district: city === draft.city ? draft.district : null,
    }));
  }

  /**
   * What the list asks the server, without the page: the filters, and the search as asked — the list and its Excel
   * alike.
   */
  private question(f: Partial<Asked>): Omit<ExportTrackedOrdersParams, 'Format'> {
    // 0 is "no stage yet", a filter of its own on the server: it travels beside the ids, an alternative to them.
    const stageIds = f.stageIds?.filter((id) => id !== 0);
    return {
      // The order's state and DHL's step are two questions, asked together: both must hold.
      Statuses: f.status ? [f.status] : undefined,
      CarrierSteps: f.carrierSteps?.length ? f.carrierSteps : undefined,
      ...presetWindow(f.period ?? 'all', f.from, f.to),
      DateOf: f.period ? (f.dateOf ?? undefined) : undefined,
      SearchTerm: f.search?.term,
      SearchIn: f.search?.scope,
      Channel: f.channel ?? undefined,
      Kind: f.orderKind ?? undefined,
      ProductKindId: f.productKindId ?? undefined,
      ProductGroupId: f.productGroupId ?? undefined,
      Fulfilment: f.fulfilment ?? undefined,
      ProductId: f.productId ?? undefined,
      ChainType: f.chainType ?? undefined,
      Size: f.size ?? undefined,
      Figure: f.figure ?? undefined,
      Plating: f.plating ?? undefined,
      StageIds: stageIds?.length ? stageIds : undefined,
      WithoutStage: f.stageIds?.includes(0) ? true : undefined,
      UrgentOnly: f.urgentOnly || undefined,
      Call: f.call ?? undefined,
      UpdatedOnly: f.updatedOnly || undefined,
      DuplicatesOnly: f.duplicatesOnly || undefined,
      ConflictsOnly: f.conflictsOnly || undefined,
      DhlConflictsOnly: f.dhlConflictsOnly || undefined,
      CustomerKey: f.customerKey ?? undefined,
      PaymentMethod: f.paymentMethod ?? undefined,
      PaymentStatus: f.paymentStatus ?? undefined,
      PaymentNote: f.paymentNote ?? undefined,
      OrderNote: f.orderNote ?? undefined,
      CancelReason: f.cancelReason ?? undefined,
      City: f.city ?? undefined,
      District: f.district ?? undefined,
    };
  }

  /** The place to send with the search: none for everywhere, and none for an empty box. */
  private searchedIn(search: string | undefined): OrderSearchScope | undefined {
    const scope = this.searchIn();
    return search?.trim() && scope !== 'Everywhere' ? scope : undefined;
  }

  /** The search a term in the box asks, where the choice under it says to look — without the spaces around it. */
  private searchOf(term: string | undefined): Search {
    const trimmed = term?.trim();
    return { term: trimmed, scope: this.searchedIn(trimmed) };
  }

  /** A search by letters with fewer than the server takes. */
  private tooFewLetters(search: Search): boolean {
    return search.scope === 'Letters' && letterCount(search.term) < MIN_LETTERS;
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
    if (!f.search.trim() || !SCOPES_READING_PIECES.includes(scope)) return null;
    const setup = this.setup();
    const kind = setup?.kinds.find((k) => k.id === f.productKindId);
    const group = setup?.kinds.flatMap((k) => k.groups).find((g) => g.id === f.productGroupId);
    const stage = f.stageIds.length ? this.stagesLabel(f.stageIds) : undefined;
    const pieces = [
      this.productFilter().picked()?.name ?? kind?.name,
      group?.name,
      f.fulfilment ? this.t(`orderTracking.fulfilment.${f.fulfilment}`) : undefined,
      f.chainType,
      f.size,
      f.figure,
      f.plating,
      stage,
    ].filter((part): part is string => !!part);
    const what = this.t(`orderTracking.list.searchNote.${scope}`);
    return pieces.length
      ? `${what} ${this.t('orderTracking.list.searchNote.pieces', { pieces: pieces.join(' / ') })}`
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
      queryParams: this.toAddress(this.criteria()),
    });
    window.open(this.router.serializeUrl(tree), '_blank', 'noopener');
    this.draft.update((draft) => ({ ...draft, search: '' }));
  }

  protected readonly listFailure = computed(() =>
    this.orders.viewFailed()
      ? problemMessage(this.orders.error(), this.t('orderTracking.list.loadFailed'))
      : null,
  );

  /**
   * The orders the list shows, as the Excel — the same filter, one row per piece. By letters with one typed, the search
   * the list still shows.
   */
  protected readonly exportFn = () => {
    return this.api.exportTrackedOrders({ ...this.question(this.criteria()), Format: 'Excel' });
  };

  protected readonly exportFileName = () => `siparisler-${format(new Date(), 'yyyy-MM-dd')}.xlsx`;

  /** The rows the desk table draws: a row per piece, each order's together. */
  protected readonly rows = computed(() => pieceRows(this.orders.items()));
  protected readonly pieceGroup = PIECE_GROUP;

  /** The desk table's sort, without the group PrimeNG puts in front of the column clicked. */
  protected sortOrders(event: Parameters<typeof sortOfOrders>[0]): void {
    const sort = sortOfOrders(event);
    if (sort) this.orders.onSort(sort);
  }

  protected readonly phoneSortOptions = computed(() =>
    labelledOptions(this.t, PHONE_SORT_KEYS, 'orderTracking.list.sort'),
  );

  /**
   * The phone's choice as the table holds it: no sort is the list's own, newest order first. A sort the desk's heads set
   * that the phone does not offer ("Tutar") matches none, and the choice shows its title.
   */
  protected readonly phoneSort = computed(() => {
    const field = this.orders.sortField() ?? 'orderedAt';
    const order = this.orders.sortField() ? this.orders.sortOrder() : -1;
    return PHONE_SORT_KEYS.find(
      (key) => PHONE_SORTS[key].field === field && PHONE_SORTS[key].order === order,
    );
  });

  /**
   * Written to the table's sort as it stands, not through `onSort`: that turns a first click on a date round to newest
   * first, and "Eski siparişler önce" would come back as its opposite.
   */
  protected setPhoneSort(key: PhoneSort): void {
    const { field, order } = PHONE_SORTS[key];
    this.orders.sortField.set(field);
    this.orders.sortOrder.set(order);
  }

  // ── tick pieces, set one stage ───────────────────────────────────────────

  /**
   * The pieces ticked — let go of when the question changes (a filter, the search); kept through the phone's next page,
   * the desk's paging and a refresh for a new order (`keepTicks`). The desk's header box ticks its page and leaves the
   * other pages' ticks alone (`selectionPageOnly`).
   */
  protected readonly selected = linkedSignal<
    { criteria: unknown; orders: readonly TrackedOrderListItemDto[] },
    PieceRow[]
  >({
    source: () => ({ criteria: this.orders.appliedCriteria(), orders: this.orders.visibleItems() }),
    computation: (source, previous) =>
      previous && previous.source.criteria === source.criteria
        ? keepTicks(previous.value, source.orders)
        : [],
  });

  /**
   * On a phone the list is a list of links: "Seç" turns its pieces into checkboxes until "Bitti". Leaving the phone's
   * layout ends it — the wider table has no "Bitti", and its order links would stay dead.
   */
  protected readonly selecting = linkedSignal({
    source: this.nav.isMobile,
    computation: () => false,
  });

  /** The stage the ticked pieces move to — 0 is "no stage" — picked in the bar under the list. */
  protected readonly batchStageId = signal<number | null>(null);
  protected readonly applying = signal(false);

  /** The ticked pieces' ids — a phone's checkbox asks of each piece it draws. */
  protected readonly pickedIds = computed(() => new Set(this.selected().map((row) => row.line.id)));

  protected togglePiece(order: TrackedOrderListItemDto, line: PieceRow['line']): void {
    this.selected.update((rows) =>
      rows.some((row) => row.line.id === line.id)
        ? rows.filter((row) => row.line.id !== line.id)
        : [...rows, { order, line }],
    );
  }

  protected toggleSelecting(): void {
    this.selecting.update((on) => !on);
    this.selected.set([]);
  }

  /** Moves every ticked piece at once; a cancelled order's pieces are passed over, and the toast says how many. */
  protected async applyStage(): Promise<void> {
    const stageId = this.batchStageId();
    if (stageId === null || !this.selected().length) return;
    // A failure keeps the ticks for another try; the interceptor said why.
    await runBusy(this.applying, async () => {
      const result = await lastValueFrom(
        this.api.setTrackedOrderLinesStage({
          lineIds: this.selected().map((row) => row.line.id),
          stageId: stageId === 0 ? null : stageId,
        }),
      );
      const stage =
        stageId === 0
          ? this.t('orderTracking.list.withoutStage')
          : (this.stages().find((s) => s.id === stageId)?.name ?? '');
      this.toast.success(this.t('orderTracking.batch.done', { count: result.moved, stage }));
      if (result.skipped > 0)
        this.toast.warn(this.t('orderTracking.batch.skipped', { count: result.skipped }));
      this.selected.set([]);
      this.selecting.set(false);
      this.reloadOrders();
    });
  }

  /**
   * What a row says of the money, when anything is awaited: "Havale bekleniyor" for a promised transfer, else
   * "Ödeme bekleniyor". A received or unsaid payment says nothing — the row stays short.
   */
  protected paymentTag(order: TrackedOrderListItemDto): string | null {
    if (order.paymentStatus !== 'Awaiting') return null;
    return this.t(
      order.paymentMethod === 'BankTransfer'
        ? 'orderTracking.list.transferAwaited'
        : 'orderTracking.paymentStatus.Awaiting',
    );
  }

  /** A piece's name, and how many of it — "Harf Kolye ×2". */
  protected pieceName(line: TrackedOrderListItemDto['lines'][number]): string {
    return `${line.productName}${line.quantity > 1 ? ` ×${line.quantity}` : ''}`;
  }

  /** The order note's lines — each ready-made note the tenant added sits on a line of its own. */
  protected noteLines(note: string | null): string[] {
    return (note ?? '')
      .split('\n')
      .map((line) => line.trim())
      .filter((line) => line.length > 0);
  }

  /**
   * The line's chosen values in a row: figure, size, chain, plating, stone — what the eye checks against the picture. A
   * necklace with two charms shows both, in the order the piece holds them.
   */
  protected attributesOf(line: TrackedOrderListItemDto['lines'][number] | undefined): string {
    return line
      ? ROW_ATTRIBUTES.flatMap((field) =>
          line.choices.filter((choice) => choice.field === field).map((choice) => choice.value),
        ).join(' / ')
      : '';
  }

  private fromAddress(): {
    filters: Filters;
    searchIn: OrderSearchScope;
    order: number | null;
  } {
    const query = this.route.snapshot.queryParamMap;
    const id = (key: string) => (isRecordId(query.get(key)) ? Number(query.get(key)) : null);
    const status = query.get('status') as TrackedOrderStatus | null;
    const period = query.get('period') as Period | null;
    const dateOf = query.get('dateOf') as OrderDate | null;
    // A day in the address, as `formatDay` writes it; anything else is no day.
    const day = (key: string) => {
      const value = query.get(key);
      return value && /^\d{4}-\d{2}-\d{2}$/.test(value) ? parseDay(value) : null;
    };
    return {
      filters: {
        search: query.get('q') ?? '',
        status: status && ORDER_STATUSES.includes(status) ? status : null,
        carrierSteps: carrierStepsFromAddress(query.get('dhl')),
        period: period && PERIODS.includes(period) ? period : null,
        from: period === 'custom' ? day('from') : null,
        to: period === 'custom' ? day('to') : null,
        dateOf:
          period && PERIODS.includes(period) && dateOf && dateOf !== 'Ordered' && DATES.includes(dateOf)
            ? dateOf
            : null,
        channel: (query.get('channel') as OrderChannel | null) ?? null,
        orderKind: (query.get('orderKind') as OrderKind | null) ?? null,
        productKindId: id('kind'),
        productGroupId: id('group'),
        fulfilment: (query.get('fulfilment') as CatalogFulfilment | null) ?? null,
        productId: id('product'),
        chainType: query.get('chain'),
        size: query.get('size'),
        figure: query.get('figure'),
        plating: query.get('plating'),
        stageIds: stagesFromAddress(query.get('stage')),
        urgentOnly: query.get('urgent') === '1' ? true : null,
        call: callFromAddress(query.get('call')),
        updatedOnly: query.get('updated') === '1' ? true : null,
        duplicatesOnly: query.get('duplicates') === '1' ? true : null,
        conflictsOnly: query.get('conflicts') === '1' ? true : null,
        dhlConflictsOnly: query.get('dhlconflicts') === '1' ? true : null,
        customerKey: query.get('customer'),
        paymentMethod: (query.get('payment') as OrderPaymentMethod | null) ?? null,
        paymentStatus: (query.get('paid') as OrderPaymentStatus | null) ?? null,
        paymentNote: query.get('note'),
        orderNote: query.get('orderNote'),
        cancelReason: query.get('why'),
        city: query.get('city'),
        district: query.get('district'),
      },
      searchIn: SEARCH_SCOPES.includes(query.get('in') as OrderSearchScope)
        ? (query.get('in') as OrderSearchScope)
        : 'Everywhere',
      order: id('order'),
    };
  }

  private toAddress(f: Partial<Asked>): Record<string, string | number | null> {
    return {
      q: f.search?.term?.trim() || null,
      status: f.status ?? null,
      dhl: f.carrierSteps?.length ? f.carrierSteps.join(',') : null,
      period: f.period ?? null,
      from: f.period === 'custom' ? (formatDay(f.from) ?? null) : null,
      to: f.period === 'custom' ? (formatDay(f.to) ?? null) : null,
      dateOf: f.period ? (f.dateOf ?? null) : null,
      channel: f.channel ?? null,
      orderKind: f.orderKind ?? null,
      kind: f.productKindId ?? null,
      group: f.productGroupId ?? null,
      fulfilment: f.fulfilment ?? null,
      product: f.productId ?? null,
      chain: f.chainType ?? null,
      size: f.size ?? null,
      figure: f.figure ?? null,
      plating: f.plating ?? null,
      stage: f.stageIds?.length ? f.stageIds.join(',') : null,
      urgent: f.urgentOnly ? 1 : null,
      call: f.call ? CALL_IN_ADDRESS[f.call] : null,
      updated: f.updatedOnly ? 1 : null,
      duplicates: f.duplicatesOnly ? 1 : null,
      conflicts: f.conflictsOnly ? 1 : null,
      dhlconflicts: f.dhlConflictsOnly ? 1 : null,
      customer: f.customerKey ?? null,
      payment: f.paymentMethod ?? null,
      paid: f.paymentStatus ?? null,
      note: f.paymentNote ?? null,
      orderNote: f.orderNote ?? null,
      why: f.cancelReason ?? null,
      city: f.city ?? null,
      district: f.district ?? null,
      in: f.search?.scope ?? null,
    };
  }
}

/**
 * The stages in the address: ids joined by commas, 0 among them for "no stage given yet" (`stage=3,5,0`). A link from
 * before the box took several holds one (`stage=3`), and still opens on it. A part that is no id is let go of, as an id
 * that is none is everywhere else in the address.
 */
function stagesFromAddress(value: string | null): number[] {
  const ids = (value ?? '')
    .split(',')
    .filter((part) => part === '0' || isRecordId(part))
    .map(Number);
  return [...new Set(ids)];
}

/** The places that read what is written on a piece: the note under the box says how, and on which pieces. */
const SCOPES_READING_PIECES: readonly OrderSearchScope[] = [
  'Everywhere',
  'Personalization',
  'Letters',
];

/** The address's `call` value for each call filter. */
const CALL_IN_ADDRESS = {
  Planned: 'planned',
  Due: 'due',
  Called: 'called',
} as const satisfies Record<CallFilter, string>;

/** The call filter an address names; anything else is no filter. */
const callFromAddress = (value: string | null): CallFilter | null =>
  CALL_FILTERS.find((filter) => CALL_IN_ADDRESS[filter] === value) ?? null;

/** The columns a row's piece line shows, read as the drawer reads them; the design template is the drawer's alone. */
const ROW_ATTRIBUTES = READ_ORDER.filter((field) => field !== 'DesignTemplate');
