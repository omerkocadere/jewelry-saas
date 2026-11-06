import { formatDate } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type {
  DhlParcelListItemDto,
  DhlSuggestedOrderDto,
  DhlSuggestionDto,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore } from '@core/state';
import {
  CLOSE_BUTTON_PROPS,
  DrawerScrollBlocker,
  injectModalHistory,
  runBusy,
  ToastHelper,
} from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { LoadError } from '@shared/ui';
import { parseDay, tenantDayOf } from '@shared/utils/date-range';
import { ButtonDirective } from 'primeng/button';
import { Checkbox } from 'primeng/checkbox';
import { DrawerModule } from 'primeng/drawer';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Tag } from 'primeng/tag';
import { debounceTime, distinctUntilChanged, lastValueFrom, map } from 'rxjs';
import { CARRIER_TAG_PT, carrierSentence, carrierStepSeverity } from '../dhl-labels';
import { DhlAgreement } from './dhl-agreement';
import { DhlMatchTable, type MatchRow } from './dhl-match-table';
import { offerCells } from './dhl-offer-cells';
import {
  customerNamesOf,
  doorOf,
  expectedDoorAmountOf,
  injectMoney,
  numbersOf,
  orderAmountText,
} from './dhl-orders';

/** How many of the search's orders the sheet lists: a name or a number narrows to a handful. */
const SEARCH_PAGE_SIZE = 10;

/**
 * Whether a typed search is worth asking: two letters of a name or a phone, but any order number — "7" is the seventh
 * order, and a tenant's first orders have one digit.
 */
export const searchable = (term: string): boolean => term.length >= 2 || /^\d+$/.test(term);

/** A table row, with the one line of it a phone's card draws instead of the columns: "21 Eki · Havale / EFT". */
interface SheetRow<T> extends MatchRow<T> {
  meta: string;
}

/**
 * "Başka sipariş" — a waiting parcel tied by hand: the orders the server ranks for it, a search over all the tenant's
 * orders for one it did not rank, and any number of them ticked, since one box may carry a customer's two orders. Under
 * them the ticked orders' sum against what DHL collected; and when the one ticked order is a bank-transfer WhatsApp order
 * whose remainder is not DHL's figure, the offer to take DHL's figure as its remainder (off until ticked).
 *
 * <p>A bottom sheet of cards on a phone — the thumb is at the bottom, and the parcel stays in sight above it — and on a
 * desk a wide side drawer whose offers and search results are tables ({@link DhlMatchTable}), so the whole choice is in
 * view at once.</p>
 */
@Component({
  selector: 'app-dhl-match-sheet',
  imports: [
    ButtonDirective,
    Checkbox,
    DhlAgreement,
    DhlMatchTable,
    DrawerModule,
    DrawerScrollBlocker,
    FormsModule,
    IconField,
    InputIcon,
    InputText,
    LoadError,
    Tag,
  ],
  templateUrl: './dhl-match-sheet.html',
})
export class DhlMatchSheet {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();
  private readonly money = injectMoney();
  private readonly locale = inject(LOCALE_ID);
  protected readonly closeButtonProps = CLOSE_BUTTON_PROPS;
  protected readonly carrierStepSeverity = carrierStepSeverity;
  protected readonly carrierSentence = carrierSentence;
  protected readonly carrierTagPt = CARRIER_TAG_PT.wrap;

  readonly visible = model(false);
  /** The parcel to tie; the sheet shows nothing without one. */
  readonly parcel = input<DhlParcelListItemDto | null>(null);
  /** After the parcel was tied: the list it came from reads again. */
  readonly tied = output<void>();

  constructor() {
    // Back closes the sheet instead of leaving the page behind it.
    injectModalHistory(this.visible);
  }

  /** Each opening, and each parcel, starts from nothing picked and nothing searched. */
  private readonly opening = computed(() => ({ parcel: this.parcel(), open: this.visible() }));

  protected readonly search = linkedSignal({ source: this.opening, computation: () => '' });

  /** The search, after the typing stops — not one question a key. */
  private readonly term = toSignal(
    toObservable(this.search).pipe(
      debounceTime(250),
      map((text) => text.trim()),
      distinctUntilChanged(),
    ),
    { initialValue: '' },
  );

  // ── what is offered ──────────────────────────────────────────────────────

  private readonly suggestionsResource = rxResource({
    params: () => {
      const parcel = this.parcel();
      return this.visible() && parcel ? { id: parcel.id } : undefined;
    },
    // Suppressed: the sheet draws its own failure, with a retry.
    stream: ({ params }) => this.api.getDhlParcelSuggestions(params.id, suppressErrors()),
  });
  private readonly suggestions = valueOr(this.suggestionsResource, [] as DhlSuggestionDto[]);
  protected readonly suggestionsRead = computed(() => this.suggestionsResource.hasValue());
  protected readonly suggestionsFailed = computed(() => !!this.suggestionsResource.error());

  private readonly foundResource = rxResource({
    params: () => {
      const term = this.term();
      return this.visible() && searchable(term)
        ? { SearchTerm: term, PageSize: SEARCH_PAGE_SIZE }
        : undefined;
    },
    stream: ({ params }) => this.api.getTrackedOrders(params, suppressErrors()),
  });
  private readonly found = valueOr(this.foundResource, null);
  protected readonly searching = this.foundResource.isLoading;
  protected readonly searchFailed = computed(() => !!this.foundResource.error());

  // ── what is picked ───────────────────────────────────────────────────────

  /** The ticked orders by id, in the order they were ticked. */
  private readonly picked = linkedSignal<unknown, ReadonlyMap<number, DhlSuggestedOrderDto>>({
    source: this.opening,
    computation: () => new Map(),
  });
  protected readonly pickedIds = computed(() => [...this.picked().keys()]);
  private readonly selection = computed(() => [...this.picked().values()]);

  /** An order of the search being read for its remainder before it can be ticked. */
  protected readonly reading = signal<number | null>(null);
  protected readonly saving = signal(false);

  /** The offers, one row each: a desk's table takes the columns, a phone's card the `meta` line. */
  protected readonly suggestionRows = computed((): SheetRow<DhlSuggestionDto>[] => {
    const picked = this.picked();
    const saving = this.saving();
    const doorAmount = this.parcel()?.doorAmount ?? 0;
    return this.suggestions().map((suggestion) => {
      // When each was ordered, and how it is paid: "21 Eki · Havale / EFT".
      const date = suggestion.orders.map((o) => this.day(parseDay(o.orderedOn))).join(' + ');
      const payment = this.paymentsOf(suggestion.orders);
      return {
        source: suggestion,
        key: suggestion.orders.map((o) => o.id).join('-'),
        checked: suggestion.orders.every((o) => picked.has(o.id)),
        disabled: saving,
        muted: false,
        numbers: numbersOf(suggestion.orders),
        notes: suggestion.orders.some((o) => o.shippedByHand)
          ? [{ text: this.t('orderTracking.dhl.shippedByHand'), warn: false }]
          : [],
        ...offerCells(suggestion, doorAmount, this.t, this.money),
        date,
        payment,
        meta: [date, payment].filter(Boolean).join(' · '),
      };
    });
  });

  protected readonly foundRows = computed((): SheetRow<TrackedOrderListItemDto>[] | null => {
    const page = this.found();
    if (!page) return null;
    const picked = this.picked();
    const parcelId = this.parcel()?.id;
    const saving = this.saving();
    const reading = this.reading();
    return page.items.map((order) => {
      // An order may hold one DHL parcel: one that holds another is shown, and cannot be ticked.
      const heldElsewhere = order.dhlParcelId !== null && order.dhlParcelId !== parcelId;
      const date = this.day(parseDay(tenantDayOf(order.orderedAt)));
      const payment = order.paymentMethod
        ? this.t(`orderTracking.payment.${order.paymentMethod}`)
        : '';
      // Where it stands: a cancelled order may be picked by hand, and says so.
      const status = this.t(`orderTracking.status.${order.status}`);
      return {
        source: order,
        key: String(order.id),
        checked: picked.has(order.id),
        disabled: heldElsewhere || saving || reading === order.id,
        muted: heldElsewhere,
        numbers: `#${order.number}`,
        notes: [
          { text: status, warn: false },
          ...(heldElsewhere
            ? [{ text: this.t('orderTracking.dhl.sheet.otherParcel'), warn: true }]
            : []),
        ],
        name: { text: order.customerName },
        city: { text: order.city },
        date,
        payment,
        // The figure a ticked order stands for beside DHL's; until it is ticked (a bank-transfer order's remainder is read
        // then), its total.
        amount: { text: this.foundAmount(picked.get(order.id), order) },
        meta: [order.city, date, payment, status].filter(Boolean).join(' · '),
      };
    });
  });

  private foundAmount(ticked: DhlSuggestedOrderDto | undefined, order: TrackedOrderListItemDto) {
    return ticked ? orderAmountText(ticked, this.t, this.money) : this.money(order.total);
  }

  private day(date: Date): string {
    return formatDate(date, 'd MMM', this.locale);
  }

  private paymentsOf(orders: readonly DhlSuggestedOrderDto[]): string {
    return orders
      .map((o) => (o.paymentMethod ? this.t(`orderTracking.payment.${o.paymentMethod}`) : null))
      .filter((label, i, all): label is string => !!label && all.indexOf(label) === i)
      .join(', ');
  }

  protected readonly selectedLine = computed(() =>
    this.t('orderTracking.dhl.sheet.selected', { count: this.picked().size }),
  );

  /** Which parcel "Eşleştir" ties the ticked orders to — all of them, to this one: "MEHMET KAYA · 123456788619". */
  protected readonly tieLine = computed(() => {
    const parcel = this.parcel();
    return parcel
      ? this.t('orderTracking.dhl.sheet.tieLine', {
          recipient: parcel.recipientName,
          tracking: parcel.trackingNumber,
        })
      : '';
  });

  /**
   * The ticked orders' customers when they are more than one: a box usually carries one customer's orders, so a mix is
   * asked about. Only a warning — the server ties any of the tenant's free orders, and a name spelled another way may
   * still be one person.
   */
  protected readonly mixedCustomers = computed(() => {
    const names = customerNamesOf(this.selection());
    return names.length > 1
      ? this.t('orderTracking.dhl.sheet.mixedCustomers', { names: names.join(', ') })
      : null;
  });

  /** The ticked orders' sum beside DHL's figure: "3.000 ₺ = DHL 3.000 ₺", or ≠. */
  protected readonly sumLine = computed(() => {
    const dhl = this.parcel()?.doorAmount ?? 0;
    const sum = this.selection().reduce((total, order) => total + doorOf(order), 0);
    return this.t(
      sum === dhl ? 'orderTracking.dhl.sheet.sumEqual' : 'orderTracking.dhl.sheet.sumDiffers',
      { sum: this.money(sum), dhl: this.money(dhl) },
    );
  });

  /**
   * DHL's figure may become the remainder of exactly one ticked order, a WhatsApp order paid by bank transfer (the only
   * kind that has one), when it is not that already — and not above the order's total, which the order refuses.
   */
  protected readonly offersTake = computed(() => {
    const parcel = this.parcel();
    const [only, ...more] = this.selection();
    return (
      !!parcel &&
      !!only &&
      more.length === 0 &&
      only.channel === 'WhatsApp' &&
      only.paymentMethod === 'BankTransfer' &&
      only.expectedDoorAmount !== parcel.doorAmount &&
      parcel.doorAmount <= only.total
    );
  });

  protected readonly takeLabel = computed(() =>
    this.t('orderTracking.dhl.sheet.takeAmount', {
      amount: this.money(this.parcel()?.doorAmount ?? 0),
    }),
  );

  /** "Kalan tahsilatı DHL'e göre yap" — off by default, and off again whenever the ticked orders change. */
  protected readonly take = linkedSignal({ source: this.picked, computation: () => false });

  protected toggleSuggestion(suggestion: DhlSuggestionDto): void {
    const all = suggestion.orders.every((o) => this.picked().has(o.id));
    this.picked.update((current) => {
      const next = new Map(current);
      for (const order of suggestion.orders) {
        if (all) next.delete(order.id);
        else next.set(order.id, order);
      }
      return next;
    });
  }

  /**
   * An order the search found, ticked or let go of. The list's row does not carry a bank-transfer order's remainder,
   * so a WhatsApp one is read whole first: its figure beside DHL's, and the offer of DHL's, hang on it.
   */
  protected async toggleFound(order: TrackedOrderListItemDto): Promise<void> {
    if (this.picked().has(order.id)) {
      this.picked.update((current) => {
        const next = new Map(current);
        next.delete(order.id);
        return next;
      });
      return;
    }

    let remaining: number | null = null;
    if (order.channel === 'WhatsApp' && order.paymentMethod === 'BankTransfer') {
      // The sheet the read was asked from: a slow answer that lands after the sheet moved to another parcel — or was
      // closed and opened again — must not tick an order in that one's selection.
      const askedFor = this.opening();
      this.reading.set(order.id);
      // A refusal is toasted by the interceptor, and the order stays unticked.
      const detail = await lastValueFrom(this.api.getTrackedOrder(order.id))
        .catch(() => null)
        .finally(() => this.reading.set(null));
      if (!detail || this.opening() !== askedFor) return;
      remaining = detail.remainingCollection;
    }

    const picked: DhlSuggestedOrderDto = {
      id: order.id,
      number: order.number,
      customerName: order.customerName,
      city: order.city,
      orderedOn: tenantDayOf(order.orderedAt),
      channel: order.channel,
      paymentMethod: order.paymentMethod,
      expectedDoorAmount: expectedDoorAmountOf(order.paymentMethod, order.total, remaining),
      total: order.total,
      // As the server reads it for an offer: a WhatsApp order moves past Open only by a person's hand.
      shippedByHand:
        order.channel === 'WhatsApp' && order.status !== 'Open' && order.status !== 'Cancelled',
    };
    this.picked.update((current) => new Map(current).set(order.id, picked));
  }

  protected retrySuggestions(): void {
    this.suggestionsResource.reload();
  }

  protected retrySearch(): void {
    this.foundResource.reload();
  }

  /** "Eşleştir": the ticked orders take the parcel; DHL's figure goes with it only where it was offered and ticked. */
  protected async tie(): Promise<void> {
    const parcel = this.parcel();
    const orderIds = this.pickedIds();
    if (!parcel || orderIds.length === 0) return;
    await runBusy(
      this.saving,
      () =>
        lastValueFrom(
          this.api.tieDhlParcel(parcel.id, {
            orderIds,
            takeDhlAmount: this.take() && this.offersTake(),
          }),
        ),
      () => {
        this.toast.success(this.t('orderTracking.dhl.tiedToast'));
        this.tied.emit();
        this.visible.set(false);
      },
    );
  }

  /** The parcel's second line: where it went, when it left, its number. */
  protected readonly parcelMeta = computed(() => {
    const parcel = this.parcel();
    return parcel
      ? [parcel.city, this.day(parseDay(parcel.shippedOn)), parcel.trackingNumber].join(' · ')
      : '';
  });

  protected readonly parcelAmount = computed(() =>
    this.t('orderTracking.dhl.sheet.atDoor', {
      amount: this.money(this.parcel()?.doorAmount ?? 0),
    }),
  );
}
