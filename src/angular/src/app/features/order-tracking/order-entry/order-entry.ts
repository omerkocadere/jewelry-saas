import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, effect, inject, LOCALE_ID, signal, untracked } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { applyEach, applyWhen, disabled, form, maxLength } from '@angular/forms/signals';
import { ActivatedRoute, Router } from '@angular/router';
import type {
  AddressWarning,
  CatalogProductDto,
  CatalogVariant,
  CreateTrackedOrderCommand,
  CustomerChange,
  OrderCustomerDto,
  OrderPaymentMethod,
  OrderPaymentStatus,
  ParsedAddress,
  TrackedOrderDetailDto,
  TrackedOrderLineRequest,
  VariantMappingDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT, type TranslateFn } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore } from '@core/state';
import { ConfirmDialogHelper, STICKY_CARD_FOOTER, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import {
  atLeast,
  atMost,
  requiredWhen,
  requiredWhenTouched,
  SIGNAL_FORM,
  submitForBody,
  submitToApi,
} from '@shared/forms';
import { isWholePhone, PhonePipe } from '@shared/phone';
import { isRecordId } from '@shared/routing/record-id';
import { LoadError, PageHeader } from '@shared/ui';
import { formatDay, parseDay, tenantDayOf } from '@shared/utils/date-range';
import { labelledOptions } from '@shared/utils/labelled-options';
import { endOfDay, endOfToday, min, startOfMinute, startOfToday } from 'date-fns';
import { debounceTime, filter, fromEvent, lastValueFrom, map, merge, switchMap, timer } from 'rxjs';
import { AutoComplete, type AutoCompleteCompleteEvent } from 'primeng/autocomplete';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import type { CardPassThrough } from 'primeng/types/card';
import { Checkbox } from 'primeng/checkbox';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { RadioButton } from 'primeng/radiobutton';
import { Select } from 'primeng/select';
import { Tag } from 'primeng/tag';
import { Textarea } from 'primeng/textarea';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { DatePresets } from '../date-presets';
import { activeNames, keptOptions, listedOptions, NoteChoices, withNote } from '../note-choices';
import {
  choiceOf,
  choiceSlots,
  isChoiceField,
  offered,
  optionsOf,
  ORDER_PAYMENT_STATUSES,
  PAYMENT_METHODS,
  type ChoiceSlot,
} from '../order-labels';
import { customerEditOf } from './customer-edit';
import { CustomerDrawer } from '../customer-drawer/customer-drawer';
import { OrderDetail } from '../order-detail/order-detail';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { injectPlaceOptions } from '../place-options';
import { defaultPlating } from './line-defaults';
import { ProductPicker } from './product-picker/product-picker';
import {
  amountLeftBehind,
  changesWhatIkasOwns,
  markSwitchState,
  marksOnSave,
  piecesSum,
  productChanged,
  unmarksOnSave,
  type OrderSave,
} from './web-edit';

/** One piece as the form holds it: the product picked, and what to make it as. */
interface LineDraft {
  id: number | null;
  /**
   * Null for a piece the catalogue never knew — a web order's, copied by a resend: saved again it stays the product it
   * is; "Ürünü değiştir" gives it one.
   */
  catalogProductId: number | null;
  product: Pick<CatalogProductDto, 'name' | 'thumbnailUrl' | 'personalizationPrompt' | 'variants'>;
  quantity: number | null;
  unitPrice: number | null;
  personalization: string;
  /**
   * What it is made as, one choice a list the form draws ({@link choiceSlots}) — a necklace with two charms holds two
   * figures — then what it holds under an option the product no longer has, or under none, kept as it is.
   */
  choices: ChoiceSlot[];
  fontByImage: boolean;
}

/**
 * What the form draws for one of a piece's choices: what it reads under, and the list it is picked from — none for a
 * choice kept as it is, shown as text.
 */
interface ChoiceList {
  label: string;
  options: { name: string }[] | null;
}

interface Draft {
  pasted: string;
  customerName: string;
  phone: string;
  city: string | null;
  district: string | null;
  addressLine: string;
  /**
   * The day and time the customer wrote — now on a new order, the order's own moment on an edit, either set right by
   * hand. Sent only when set by hand (`dirty`): left alone, a new order is stamped by the server when it is saved and an
   * edit keeps its moment to the second.
   */
  orderedAt: Date | null;
  specialShipDate: Date | null;
  isUrgent: boolean;
  paymentMethod: OrderPaymentMethod | null;
  paymentStatus: OrderPaymentStatus | null;
  /** One of the tenant's ready-made payment notes, picked — never typed. */
  paymentNote: string | null;
  /**
   * "Kalan tahsilat" of a WhatsApp order paid by bank transfer: what DHL collects at the door, 0 when the whole amount
   * came by transfer. Held for any order, sent only by that one.
   */
  remainingCollection: number | null;
  shippingFee: number | null;
  giftNote: string;
  note: string;
  lines: LineDraft[];
  /** On an edit to another name or phone of a customer with other orders: which it is — sent only then. */
  customerChange: CustomerChange | null;
  /** The order's "Güncellendi" switch as the tenant holds it — an edit opens on the order's own mark, sent on every save. */
  markUpdated: boolean;
  /** A web order's amount, the web shop's figure set right by hand; a WhatsApp order's is its pieces summed. */
  total: number | null;
}

const blank = (): Draft => ({
  pasted: '',
  customerName: '',
  phone: '',
  city: null,
  district: null,
  addressLine: '',
  orderedAt: startOfMinute(new Date()),
  specialShipDate: null,
  isUrgent: false,
  // Most WhatsApp orders are paid at the door (Ünal Bey): the form starts there, and the box stays open.
  paymentMethod: 'CashOnDelivery',
  paymentStatus: null,
  paymentNote: null,
  remainingCollection: 0,
  shippingFee: 0,
  giftNote: '',
  note: '',
  lines: [],
  customerChange: null,
  markUpdated: false,
  total: null,
});

/** A field's value as the server takes it: trimmed, and no text at all as null. */
const text = (value: string | null | undefined): string | null => value?.trim() || null;

/** The field each question about the pasted message is about. */
const ASKED_ABOUT = {
  NameMissing: 'customerName',
  PhoneMissing: 'phone',
  PhoneAmbiguous: 'phone',
  CityMissing: 'city',
  CityAmbiguous: 'city',
  DistrictMissing: 'district',
  DistrictAmbiguous: 'district',
} as const satisfies Record<AddressWarning, keyof Draft>;

/**
 * The order's own card. On a phone it is the sticky footer alone. On a desk the card is one window
 * tall at most (its column caps it, as the counter's fiş does): the fields scroll inside it and the
 * total and the save stay where the eye left them. The 1 px of padding keeps a focused field's ring
 * from being cut by the scroller.
 */
const ORDER_CARD: CardPassThrough = {
  ...STICKY_CARD_FOOTER,
  root: { class: 'min-h-0 flex-1' },
  body: { class: 'flex min-h-0 flex-1 flex-col' },
  content: { class: 'min-h-0 flex-1 @4xl:-m-1 @4xl:overflow-y-auto @4xl:p-1' },
};

/**
 * Enters an order taken in a WhatsApp chat — or changes one already typed — so that someone who has
 * never done it gets it right after ten minutes' showing: "hata yapamasın".
 *
 * <p><b>The address is pasted, not typed.</b> The customer's message goes into one box and the server
 * splits it (`AddressParser`, on our own server): the name, the phone, the province, the district, the
 * rest. Each lands in its field for checking. The province is chosen from the 81, the district from that
 * province's own list — "Avcılar" cannot be filed under Ankara — and a district several provinces have
 * ("Merkez") asks which one.</p>
 *
 * <p><b>The piece is picked, not typed</b> — by its picture ({@link ProductPicker}). Its chain lengths,
 * figures and the rest are the product's own values in the web shop, offered as lists, so a 45 cm chain
 * cannot be written for a piece sold in 40, 50, 60 and 70. What to write on it stays free text, under the
 * web shop's own prompt.</p>
 *
 * <p><b>Twenty orders in a sitting</b>: saving a new order clears the form for the next, the save
 * kept under the thumb at the foot of the screen.</p>
 *
 * <p><b>A web order is edited here too</b>, set right by hand: its amount is the web shop's figure, typed, not its
 * pieces summed (the web shop's figure carries its discount, which no piece price does) — each piece's price has its
 * box all the same, as on a WhatsApp order, and changing one marks the order; its customer is no record of the tenant's, so nothing is
 * asked about their other orders; the customer's own note is shown, never edited. A change to what the web shop owns
 * marks it "Güncellendi" — the next sync then leaves it be — and the form says so before the save. A save that takes
 * the mark off asks first ({@link unmarksOnSave}).</p>
 */
@Component({
  selector: 'app-order-entry',
  imports: [
    Tag,
    CustomerDrawer,
    OrderDetail,
    RadioButton,
    AutoComplete,
    ButtonDirective,
    Card,
    Checkbox,
    CurrencyPipe,
    DatePipe,
    DatePicker,
    DatePresets,
    FloatLabel,
    InputNumber,
    InputText,
    LoadError,
    Message,
    NoteChoices,
    PageHeader,
    PhonePipe,
    ProductPicker,
    Select,
    SIGNAL_FORM,
    Textarea,
    ToggleSwitch,
  ],
  templateUrl: './order-entry.html',
})
export class OrderEntry {
  private readonly api = inject(OrderTrackingService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly nav = inject(NavigationStore);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();
  protected readonly today = startOfToday();
  /** The latest day an order can have been placed on — the time is the server's to refuse, a few minutes of clock apart. */
  private readonly endOfToday = endOfToday();
  /**
   * The phone's order-time picker in the middle of the screen. PrimeNG 22's `touchUI` lays the mask but leaves the panel
   * at the page's top left (an inline `position: absolute; top: 0`), so the place is set here, over that style.
   */
  protected readonly midScreen = 'fixed! top-1/2! left-1/2! -translate-x-1/2! -translate-y-1/2!';
  protected readonly orderCard = ORDER_CARD;

  /** The order being changed, or null for a new one. The route lets only a record id in. */
  protected readonly orderId = (() => {
    const id = inject(ActivatedRoute).snapshot.paramMap.get('id');
    return id === null ? null : Number(id);
  })();

  // ── what the form chooses from ───────────────────────────────────────────

  private readonly places = injectPlaceOptions(() => this.draft().city);
  private readonly lookups = inject(OrderTrackingLookups);
  protected readonly setup = this.lookups.setup;
  // ── a returning WhatsApp customer ────────────────────────────────────────

  /** The name box's suggestions: the tenant's customers whose name or phone holds what is typed. */
  protected readonly customerSuggestions = signal<OrderCustomerDto[]>([]);
  /**
   * The box's label and value: a picked customer's name, or the text typed. Not `optionValue="name"`, which PrimeNG
   * also reads off what is typed — `'Nu'.name` is undefined, and the form loses the field.
   */
  protected readonly nameOf = (option: OrderCustomerDto | string): string =>
    typeof option === 'string' ? option : option.name;

  protected async searchCustomers(event: AutoCompleteCompleteEvent): Promise<void> {
    // Not suppressed: the box has no failure of its own to show, so the interceptor says it once.
    const page = await lastValueFrom(
      this.api.getOrderCustomers({ SearchTerm: event.query.trim(), PageSize: 8 }),
    ).catch(() => null);
    this.customerSuggestions.set(page?.items ?? []);
  }

  /**
   * A customer picked: their name, phone and latest address fill the form — each still editable. A customer with no
   * address yet leaves the one the tenant typed or pasted.
   */
  protected pickCustomer(customer: OrderCustomerDto): void {
    this.draft.update((draft) => ({
      ...draft,
      customerName: customer.name,
      phone: customer.phone,
      ...(customer.city
        ? {
            city: customer.city,
            district: customer.district,
            addressLine: customer.addressLine ?? '',
          }
        : {}),
    }));
  }

  /**
   * "Yeni sipariş" from the customers page — `?customer=` — the customer read to fill the form, each field still
   * editable. A new order only: an edit or a repair has its own customer.
   */
  private readonly customerOf = (() => {
    const id = inject(ActivatedRoute).snapshot.queryParamMap.get('customer');
    return this.orderId === null && isRecordId(id) ? Number(id) : null;
  })();

  private readonly customerOfResource = rxResource({
    params: () =>
      this.customerOf !== null && this.repairOf === null ? this.customerOf : undefined,
    // Suppressed: a customer gone since the link was made leaves the form empty, which says it.
    stream: ({ params }) => this.api.getWhatsAppCustomer(params, suppressErrors()),
  });

  /**
   * The name and phone typed, once both are there — the customer they are, on a new order and an edit alike. Compared
   * by value, so a change elsewhere in the form asks nothing.
   */
  private readonly typedCustomer = computed(
    () => {
      const draft = this.draft();
      const name = draft.customerName.trim();
      const phone = draft.phone.trim();
      if (name.length < 2 || !isWholePhone(phone)) return undefined;
      return { name, phone };
    },
    { equal: (a, b) => a?.name === b?.name && a?.phone === b?.phone },
  );

  // A short wait inside the stream: a new name or phone typed drops the wait before anything is asked. The answer
  // carries what it was asked of, so one about the name typed before decides nothing. Not suppressed: a failed read
  // would otherwise hide the "take the payment first" warning without a word.
  private readonly knownCustomerResource = rxResource({
    params: () => this.typedCustomer(),
    stream: ({ params }) =>
      timer(400).pipe(
        // On an edit the order counts among theirs, but its own return is no warning about them.
        switchMap(() =>
          this.api.getCustomerHistory({
            name: params.name,
            phone: params.phone,
            exceptOrderId: this.orderId ?? undefined,
          }),
        ),
        map((history) => ({ ...history, ...params })),
      ),
  });
  private readonly knownCustomers = valueOr(this.knownCustomerResource, null);

  /** This customer as the tenant knows them: their earlier WhatsApp orders and their returns, either channel. */
  protected readonly knownCustomer = computed(() => {
    const typed = this.typedCustomer();
    const known = this.knownCustomers();
    return typed && known?.name === typed.name && known.phone === typed.phone ? known : null;
  });

  // ── the customer's drawer, and an order of theirs over it — nothing navigates, so what is typed stays ──

  protected readonly stages = computed(() => this.setup()?.stages ?? []);
  protected readonly openCustomerId = signal<number | null>(null);
  protected readonly openOrderId = signal<number | null>(null);

  /** The order drawer's customer: back to their drawer when it is open under it, else their drawer over it. */
  protected onCustomerOpened(customerId: number): void {
    if (this.openCustomerId() === customerId) this.openOrderId.set(null);
    else this.openCustomerId.set(customerId);
  }

  /** "Siparişlerini listede gör": in a tab of its own, so the order being typed stays. */
  protected showInList(key: string): void {
    window.open(`/order-tracking?customer=${encodeURIComponent(key)}`, '_blank');
  }

  /** The edited WhatsApp order's customer as saved, and their other WhatsApp orders. */
  private readonly savedCustomer = computed(() => {
    const detail = this.edited();
    if (!detail?.isManual) return null;
    return {
      key: detail.order.customerKey,
      name: detail.order.customerName,
      phone: detail.order.phone,
      others: detail.customerOtherOrders,
    };
  });

  /**
   * Another name or phone on an edit: the same customer spelt otherwise is set right on their other orders (said under
   * the boxes); another customer, when they have other orders, is the tenant's to say.
   */
  protected readonly customerChanges: readonly CustomerChange[] = ['Correction', 'AnotherCustomer'];

  protected readonly customerEdit = computed(() =>
    customerEditOf(this.savedCustomer(), this.typedCustomer(), this.knownCustomers() ?? undefined),
  );

  /** The tenant's ready-made platings and notes ("Katalog ve ayarlar" › "Hazır seçenekler"). */
  protected readonly readyChoices = computed(() => this.setup()?.choices);

  /** Each piece's lists, one a choice it holds ({@link choiceListsOf}). */
  protected readonly choiceLists = computed(() => {
    const mappings = this.setup()?.mappings ?? [];
    const platings = this.readyChoices()?.platingChoices ?? [];
    return this.draft().lines.map((line) => choiceListsOf(line, mappings, platings, this.t));
  });

  /** A ready-made order note tapped under its box: added to what the box holds. */
  protected addNote(note: string): void {
    this.draft.update((draft) => ({ ...draft, note: withNote(draft.note, note) }));
  }

  /** The payment note's choices: the tenant's list, alphabetical — and the note an edited order holds, kept. */
  protected readonly paymentNoteOptions = computed(() =>
    listedOptions(activeNames(this.readyChoices()?.paymentNotes), this.draft().paymentNote),
  );

  protected readonly cityOptions = this.places.cities;
  protected readonly districtOptions = this.places.districts;
  protected readonly paymentOptions = computed(() =>
    labelledOptions(this.t, PAYMENT_METHODS, 'orderTracking.payment'),
  );
  protected readonly paymentStatusOptions = computed(() =>
    labelledOptions(this.t, ORDER_PAYMENT_STATUSES, 'orderTracking.paymentStatus'),
  );

  // ── the order being edited ───────────────────────────────────────────────

  /**
   * "Tamir / bakım gönder": the delivered order a repair follows — `?repairOf=` — read to fill the new order with its
   * customer and pieces. The repair is a new order of its own; the source stays as it is.
   */
  protected readonly repairOf = (() => {
    const id = inject(ActivatedRoute).snapshot.queryParamMap.get('repairOf');
    return this.orderId === null && isRecordId(id) ? Number(id) : null;
  })();

  private readonly existingResource = rxResource({
    params: () => this.orderId ?? this.repairOf ?? undefined,
    // Suppressed: the page draws its own failure, with a retry.
    stream: ({ params }) => this.api.getTrackedOrder(params, suppressErrors()),
  });
  protected readonly loadFailed = computed(() => !!this.existingResource.error());

  /** The order being edited, once read; none on a new order or a repair. */
  private readonly edited = computed(() =>
    this.orderId !== null && this.existingResource.hasValue()
      ? this.existingResource.value()
      : null,
  );

  /**
   * The latest the order can have been placed: today, or on an edit the end of the first day its parcel left, arrived or
   * came back — the order is never moved past what happened to it.
   */
  protected readonly latestOrderedAt = computed(() => {
    const order = this.edited();
    const parcelDays = [order?.order.shippedAt, order?.deliveredAt, order?.returnedAt]
      .filter((at): at is string => !!at)
      .map(tenantDayOf)
      .sort();
    return parcelDays.length > 0
      ? min([this.endOfToday, endOfDay(parseDay(parcelDays[0]))])
      : this.endOfToday;
  });

  /** A web order is being edited: its amount typed whole, its customer no record. */
  protected readonly isWeb = computed(() => this.edited()?.isManual === false);

  /**
   * "Kalan tahsilat" has its box: a WhatsApp order paid by bank transfer, while DHL's Excel is on — the figure the
   * Excel's door amount is matched against. Web orders are never asked for it; the server refuses one.
   */
  protected readonly showsRemaining = computed(
    () => !this.isWeb() && this.draft().paymentMethod === 'BankTransfer' && !!this.setup()?.dhl.on,
  );

  /** What the customer wrote in the web shop — shown, never edited. */
  protected readonly customerNote = computed(() => this.edited()?.customerNote ?? null);

  /** When the edited order was marked "Güncellendi", if it is. */
  protected readonly markedUpdatedAt = computed(() => this.edited()?.order.markedUpdatedAt ?? null);

  /**
   * What the page is called: a new order, or — once it is read — the order being changed, by its number. The form's fields
   * hold no number, so without this nothing on an edit says which order it is.
   */
  protected readonly heading = computed(() => {
    if (this.orderId === null) return this.t('orderTracking.entry.newTitle');
    const order = this.edited()?.order;
    return order
      ? this.t('orderTracking.entry.editTitleOf', { number: order.number })
      : this.t('orderTracking.entry.editTitle');
  });

  /**
   * Under the heading: the new order's line about WhatsApp — fixed words, left off a phone — or, on an edit, who the order
   * is for and where it came by, with the web shop's own number for a web order. That is data, so a phone shows it.
   */
  protected readonly subheading = computed(() => {
    if (this.orderId === null) return this.t('orderTracking.entry.subtitle');
    const order = this.edited()?.order;
    if (!order) return undefined;
    const channel = this.t(`orderTracking.channel.${order.channel}`);
    const came = order.externalOrderNumber ? `${channel} ${order.externalOrderNumber}` : channel;
    return `${order.customerName} · ${came}`;
  });

  /**
   * Each saved piece's product, by the piece's id. A piece holds its choices on the server only while it stays on that
   * product (`TrackedOrderLineDrafts`): a new piece's, or one given another product, are each checked as a new pick.
   */
  private readonly savedProducts = computed(
    () => new Map((this.edited()?.order.lines ?? []).map((l) => [l.id, l.catalogProductId])),
  );

  /** The products of the order's pieces — their lists of values, read once the order is in. */
  private readonly existingProducts = rxResource({
    params: () => {
      if (!this.existingResource.hasValue()) return undefined;
      const ids = this.existingResource
        .value()
        .order.lines.map((l) => l.catalogProductId)
        .filter((id): id is number => id !== null);
      return ids.length ? { Ids: ids, PageSize: 50 } : undefined;
    },
    stream: ({ params }) => this.api.getOrderCatalog(params),
  });
  protected readonly loadingExisting = computed(
    () =>
      (this.orderId !== null || this.repairOf !== null) &&
      !this.existingResource.hasValue() &&
      !this.loadFailed(),
  );

  // ── the form ─────────────────────────────────────────────────────────────

  private readonly draft = signal<Draft>(blank());

  protected readonly orderForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.customerName);
      requiredWhenTouched(path.phone);
      requiredWhenTouched(path.city);
      requiredWhenTouched(path.district);
      // The district list is the province's: nothing to choose from before one is chosen.
      disabled(path.district, { when: ({ valueOf }) => !valueOf(path.city) });
      requiredWhenTouched(path.addressLine);
      requiredWhen(
        path.customerChange,
        () => this.customerEdit()?.kind === 'ask',
        'customerChangeRequired',
      );
      maxLength(path.pasted, 2000);
      maxLength(path.addressLine, 1000);
      atLeast(path.shippingFee, 0);
      // Kalan tahsilat: asked while its box shows — none is no figure, and it is never more than the order comes to. A
      // box that is hidden holds no rule: what it still holds is not sent, and must not block the save.
      applyWhen(
        path.remainingCollection,
        () => this.showsRemaining(),
        (remaining) => {
          requiredWhenTouched(remaining);
          atLeast(remaining, 0);
          atMost(remaining, () => this.total());
        },
      );
      // A web order's amount is typed: none is no amount. A WhatsApp order has no box for it.
      requiredWhen(path.total, () => this.isWeb(), 'required');
      atLeast(path.total, 0);
      applyEach(path.lines, (line) => {
        atLeast(line.quantity, 1);
        atLeast(line.unitPrice, 0);
        maxLength(line.personalization, 500);
      });
    },
    {
      submission: {
        action: async (field) => {
          if (this.orderId === null) {
            const command = this.command();
            const sent = await submitForBody(field, (o) => this.api.createTrackedOrder(command, o));
            if (sent.failure) return sent.failure;
            // A repair follows one delivered order: the form is that order's, not the next chat's — the repair opens
            // on the list instead, so the next order typed is not another repair of it.
            if (this.repairOf !== null) {
              this.toast.success(this.t('orderTracking.entry.repairSaved'));
              try {
                await this.router.navigate(['/order-tracking'], {
                  queryParams: { order: sent.body },
                });
              } catch {
                // Saved either way; staying on the form is harmless.
              }
              return undefined;
            }
            this.toast.success(this.t('orderTracking.entry.saved'));
            // The next chat is waiting: a clean form, at the top. `reset` clears what was touched too — a
            // blank form still counted as touched would show every required field red.
            field().reset(blank());
            this.forgetAsked();
            window.scrollTo({ top: 0 });
            return undefined;
          }

          // Taking a web order's mark off hands it back to ikas, whose next change of it rewrites what the tenant set
          // right: asked on the save, not on every turn of the switch. A no sends nothing and turns the switch on again.
          if (
            unmarksOnSave(this.isWeb(), this.markedUpdatedAt() !== null, this.markSwitch().on) &&
            !(await this.confirm.ask({
              header: this.t('orderTracking.field.markUpdated'),
              message: this.t('orderTracking.web.unmarkRewrites'),
            }))
          ) {
            this.draft.update((draft) => ({ ...draft, markUpdated: true }));
            return undefined;
          }

          const id = this.orderId;
          const failure = await submitToApi(field, (o) =>
            this.api.updateTrackedOrder(
              id,
              {
                ...this.save(),
                id,
                // The switch as it shows: the order's own mark unless the tenant turned it — a save that sent nothing
                // here would clear it.
                markUpdated: this.markSwitch().on,
                customerChange:
                  this.customerEdit()?.kind === 'ask' ? this.draft().customerChange : null,
              },
              o,
            ),
          );
          if (failure) return failure;
          this.toast.success(this.t('orderTracking.entry.updated'));
          try {
            await this.router.navigate(['/order-tracking'], { queryParams: { order: id } });
          } catch {
            // Saved either way; staying on the form is harmless.
          }
          return undefined;
        },
      },
    },
  );

  /** What the order comes to: a WhatsApp order's pieces and shipping; a web order's amount as typed. */
  protected readonly total = computed(() => {
    const draft = this.draft();
    if (this.isWeb()) return draft.total ?? 0;
    return this.piecesTotal() + (draft.shippingFee ?? 0);
  });

  /** What the pieces as the form holds them come to — not a web order's amount, which carries the web shop's discount. */
  protected readonly piecesTotal = computed(() => piecesSum(this.draft().lines));

  // ── "Güncellendi" ────────────────────────────────────────────────────────

  /** The edited order as it was read, saved again unchanged — what a change is measured against. */
  private readonly loaded = signal<OrderSave | null>(null);

  /**
   * Whether the save changes what the web shop owns — not the tenant's terms (urgency, the ship-after day, the notes): the
   * server marks a web order on exactly that.
   */
  private readonly changesIkasOwned = computed(() => {
    const loaded = this.loaded();
    return loaded !== null && changesWhatIkasOwns(loaded, this.save());
  });

  /**
   * A web order's pieces changed while its amount stayed the web shop's figure: the amount never follows them, so the form
   * says what they now come to and leaves the amount to the tenant.
   */
  protected readonly amountKept = computed(() => {
    const loaded = this.loaded();
    return this.isWeb() && loaded !== null && amountLeftBehind(loaded, this.save());
  });

  protected readonly markSwitch = computed(() =>
    markSwitchState(this.isWeb(), this.changesIkasOwned(), this.draft().markUpdated),
  );

  /** The switch a changed web order shows: on, and closed — the save marks it whatever it would say. */
  protected readonly markLocked = form(signal(true), (path) => disabled(path));

  /** The line under the save button: the save is about to mark a web order that was not marked. */
  protected readonly warnsOfMark = computed(() =>
    marksOnSave(this.isWeb(), this.changesIkasOwned(), this.markedUpdatedAt() !== null),
  );

  constructor() {
    // The owner files the web shop's variant types on the settings page, which is a tab away: a tab coming back to
    // the front asks for the filing again, and the boxes below follow it.
    merge(fromEvent(document, 'visibilitychange'), fromEvent(window, 'focus'))
      .pipe(
        filter(() => !document.hidden),
        debounceTime(300),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.lookups.reloadSetup());

    // The customer the customers page started this order for, into the form.
    effect(() => {
      if (!this.customerOfResource.hasValue()) return;
      const customer = this.customerOfResource.value();
      untracked(() =>
        this.draft.update((draft) => ({
          ...draft,
          customerName: customer.customerName,
          phone: customer.phone,
          city: customer.city ?? null,
          district: customer.district ?? null,
          addressLine: customer.addressLine ?? '',
        })),
      );
    });

    // An order typed earlier or synced from the web shop, into the form — and kept as read, to tell a change by.
    effect(() => {
      if (!this.existingResource.hasValue()) return;
      const detail = this.existingResource.value();
      untracked(() => {
        if (this.repairOf !== null) {
          this.draft.set(OrderEntry.repairOfDetail(detail));
          return;
        }
        this.draft.set(OrderEntry.fromDetail(detail));
        this.loaded.set(this.save());
      });
    });

    // The pieces laid out as their products are sold, once the tenant's filing of the web shop's options is in: a list
    // for each option, holding what the piece holds under it. Again when the order's products are read (their values to
    // pick from, and the web shop's prompt), and when the filing comes back changed. A repair is laid out anew once its
    // product is read (`anew`).
    effect(() => {
      const mappings = this.setup()?.mappings;
      if (!mappings) return;
      const platings = this.readyChoices()?.platingChoices ?? [];
      const products = this.existingProducts.hasValue()
        ? new Map(this.existingProducts.value().items.map((p) => [p.id, p]))
        : undefined;
      untracked(() =>
        this.draft.update((d) => ({
          ...d,
          lines: d.lines.map((l) => {
            const read =
              l.catalogProductId === null ? undefined : products?.get(l.catalogProductId);
            const product = read ?? l.product;
            const laid = choiceSlots(product.variants, mappings, l.choices);
            return {
              ...l,
              product,
              choices:
                this.repairOf !== null && read
                  ? anew(laid, product.variants, mappings, platings)
                  : laid,
            };
          }),
        })),
      );
    });
  }

  // ── the address, pasted ──────────────────────────────────────────────────

  protected readonly parsing = signal(false);
  /**
   * What the server read from the last message pasted — its questions and, where the message itself holds two
   * districts or two numbers, the candidates: the parser asks rather than guesses, and so does the form.
   */
  private readonly parsed = signal<ParsedAddress | null>(null);

  // What is still asked: a question stops once its field has a value, however the value got there — a tap on an
  // answer, a pick from the list, a typed word.
  protected readonly openWarnings = computed(() => {
    const draft = this.draft();
    return (this.parsed()?.warnings ?? []).filter((warning) => !draft[ASKED_ABOUT[warning]]);
  });
  protected readonly openCityCandidates = computed(() =>
    this.draft().city ? [] : (this.parsed()?.cityCandidates ?? []),
  );
  protected readonly openDistrictCandidates = computed(() =>
    this.draft().district ? [] : (this.parsed()?.districtCandidates ?? []),
  );
  protected readonly openPhoneCandidates = computed(() =>
    this.draft().phone ? [] : (this.parsed()?.phoneCandidates ?? []),
  );

  /** Splits the pasted message and fills what it found — never over a field already typed into. */
  protected async parse(): Promise<void> {
    const pasted = this.draft().pasted.trim();
    if (!pasted) return;
    this.parsing.set(true);
    try {
      const parsed = await lastValueFrom(this.api.parseOrderAddress({ text: pasted }));
      this.draft.update((d) => {
        const city = d.city ?? parsed.city;
        return {
          ...d,
          customerName: d.customerName || parsed.name || '',
          phone: d.phone || parsed.phone || '',
          city,
          // The message's district only where it lies in the province the form holds — never one the message put in
          // another province beside a province picked by hand.
          district:
            d.district ??
            (city !== null && (parsed.city ?? city) === city
              ? this.districtIn(city, parsed.district)
              : null),
          addressLine: d.addressLine || parsed.addressLine || '',
        };
      });
      this.parsed.set(parsed);
    } catch {
      // The interceptor already said what went wrong; the fields stay as they were.
    } finally {
      this.parsing.set(false);
    }
  }

  /** A province picked for a district that several provinces have — and that district with it. */
  protected pickCity(city: string): void {
    // The district the message named, waiting for its province to be picked.
    const parsed = this.parsed();
    const named = parsed?.cityCandidates.length ? parsed.district : null;
    this.draft.update((d) => ({
      ...d,
      city,
      district: this.districtIn(city, named ?? d.district),
    }));
  }

  /** Another province, from the list: a district of the old one is no district of it. */
  protected onCityChange(city: string | null): void {
    this.draft.update((d) => ({ ...d, city, district: this.districtIn(city, d.district) }));
  }

  /** The district, if the province has it — kept while the place list is still on its way. */
  private districtIn(city: string | null, district: string | null): string | null {
    const places = this.places.all();
    return !district ||
      !places.length ||
      places.find((p) => p.city === city)?.districts.includes(district)
      ? district
      : null;
  }

  /** One of the two districts the message named. */
  protected pickDistrict(district: string): void {
    this.draft.update((d) => ({ ...d, district }));
  }

  /** One of the two numbers the message held. */
  protected pickPhone(phone: string): void {
    this.draft.update((d) => ({ ...d, phone }));
  }

  /** The order was saved and the form is blank again: nothing of the last message is asked any more. */
  private forgetAsked(): void {
    this.parsed.set(null);
  }

  // ── the pieces ───────────────────────────────────────────────────────────

  protected readonly pickerOpen = signal(false);
  /** The line whose product is being changed, or null when the picker adds a new one. */
  private readonly replacing = signal<number | null>(null);

  protected addLine(): void {
    this.replacing.set(null);
    this.pickerOpen.set(true);
  }

  protected changeProduct(index: number): void {
    this.replacing.set(index);
    this.pickerOpen.set(true);
  }

  protected onPicked(product: CatalogProductDto): void {
    const index = this.replacing();
    this.draft.update((d) => {
      const lines = [...d.lines];
      const fresh = OrderEntry.lineFor(
        product,
        this.setup()?.mappings ?? [],
        this.readyChoices()?.platingChoices ?? [],
      );
      if (index === null) lines.push(fresh);
      else lines[index] = productChanged(lines[index], fresh);
      return { ...d, lines };
    });
  }

  /**
   * The payment method was changed by hand: Kalan tahsilat starts over at 0 — a transfer is taken to be the whole amount
   * until the tenant says some is left. Not an effect: an order opened for an edit sets the method too, and keeps its figure.
   */
  protected onPaymentMethodChange(): void {
    this.draft.update((draft) => ({ ...draft, remainingCollection: 0 }));
  }

  protected removeLine(index: number): void {
    this.draft.update((d) => ({ ...d, lines: d.lines.filter((_, i) => i !== index) }));
  }

  protected retryLoad(): void {
    this.existingResource.reload();
  }

  // ── to and from the wire ─────────────────────────────────────────────────

  /** A new order, or a repair: a WhatsApp order, its total summed on the server. */
  private command(): CreateTrackedOrderCommand {
    return { ...this.order(), repairOf: this.repairOf };
  }

  /**
   * What the "Güncelle" form saves of an order. A web order's amount is sent as typed; a WhatsApp order's is its pieces
   * summed on the server, so none is sent.
   */
  private save(): OrderSave {
    return { ...this.order(), total: this.isWeb() ? this.draft().total : null };
  }

  /** The order as the form holds it, as the server takes it — on a new order and an edit alike. */
  private order(): Omit<CreateTrackedOrderCommand, 'repairOf'> {
    const d = this.draft();
    const saved = this.savedProducts();
    const holds = (l: LineDraft) =>
      l.id !== null && saved.has(l.id) && saved.get(l.id) === l.catalogProductId;
    return {
      customerName: d.customerName.trim(),
      phone: d.phone.trim(),
      city: d.city ?? '',
      district: d.district ?? '',
      addressLine: d.addressLine.trim(),
      orderedAt:
        this.orderForm.orderedAt().dirty() && d.orderedAt ? d.orderedAt.toISOString() : null,
      paymentMethod: d.paymentMethod,
      paymentStatus: d.paymentStatus,
      paymentNote: text(d.paymentNote),
      // Only a WhatsApp order paid by bank transfer holds one — 0 when none is typed; any other the server refuses.
      remainingCollection:
        !this.isWeb() && d.paymentMethod === 'BankTransfer' ? (d.remainingCollection ?? 0) : null,
      shippingFee: d.shippingFee ?? 0,
      giftNote: text(d.giftNote),
      note: text(d.note),
      specialShipDate: formatDay(d.specialShipDate) ?? null,
      isUrgent: d.isUrgent,
      lines: d.lines.map((l): TrackedOrderLineRequest => ({
        id: l.id,
        catalogProductId: l.catalogProductId,
        quantity: l.quantity ?? 0,
        unitPrice: l.unitPrice ?? 0,
        personalization: text(l.personalization),
        // One a list, blank ones too: the server names a wrong one by its place, so the form marks that list. A held
        // one goes back under its own option, none included — on a piece that holds it; on any other, every choice is
        // a pick, under its list's option. The web shop's options no column takes are never sent.
        choices: l.choices.map((slot) => {
          const { field, option, value } = holds(l) ? choiceOf(slot) : slot;
          return { field, option, value: text(value) };
        }),
        fontByImage: l.fontByImage,
      })),
    };
  }

  private static lineFor(
    product: CatalogProductDto,
    mappings: readonly VariantMappingDto[],
    platings: readonly string[],
  ): LineDraft {
    // GOLD to start with: under the web shop's option that sells it, or from the tenant's own list, with no option.
    const gold = defaultPlating(offered(product.variants, mappings, 'Plating'), platings);
    const option =
      optionsOf(product.variants, mappings, 'Plating').find((v) => v.values.includes(gold))?.name ??
      null;
    return {
      id: null,
      catalogProductId: product.id,
      product,
      quantity: 1,
      unitPrice: product.price ?? 0,
      personalization: '',
      choices: choiceSlots(
        product.variants,
        mappings,
        gold ? [{ field: 'Plating', option, value: gold }] : [],
      ),
      fontByImage: false,
    };
  }

  /** The number of the order a repair follows, once it is read. */
  protected readonly repairNumber = computed(() =>
    this.repairOf !== null && this.existingResource.hasValue()
      ? this.existingResource.value().order.number
      : null,
  );

  /**
   * A repair, filled from the delivered order it follows: the customer and the pieces as new pieces, free; the tenant says
   * what is to be done in the note, and decides the rest anew.
   */
  private static repairOfDetail(detail: TrackedOrderDetailDto): Draft {
    const source = OrderEntry.fromDetail(detail);
    return {
      ...blank(),
      customerName: source.customerName,
      phone: source.phone,
      city: source.city,
      district: source.district,
      addressLine: source.addressLine,
      lines: source.lines.map((line) => ({ ...line, id: null, unitPrice: 0 })),
    };
  }

  private static fromDetail(detail: TrackedOrderDetailDto): Draft {
    const o = detail.order;
    return {
      ...blank(),
      customerName: o.customerName,
      phone: o.phone,
      city: o.city,
      district: o.district,
      addressLine: detail.addressLine,
      orderedAt: new Date(o.orderedAt),
      specialShipDate: o.specialShipDate ? parseDay(o.specialShipDate) : null,
      isUrgent: o.isUrgent,
      paymentMethod: o.paymentMethod,
      paymentStatus: o.paymentStatus,
      paymentNote: o.paymentNote ?? null,
      remainingCollection: detail.remainingCollection ?? 0,
      shippingFee: detail.shippingFee,
      giftNote: o.giftNote ?? '',
      note: o.note ?? '',
      // The order's own mark: a save that does not touch the switch keeps it.
      markUpdated: o.markedUpdatedAt !== null,
      total: o.total,
      // Every piece, one the catalogue never knew too: a piece left out of the form would be deleted by the save.
      lines: o.lines.map((l) => ({
        id: l.id,
        catalogProductId: l.catalogProductId,
        // The product as it was ordered; its values come with the setup's catalogue read on change.
        product: {
          name: l.productName,
          thumbnailUrl: l.thumbnailUrl,
          personalizationPrompt: null,
          variants: [],
        },
        quantity: l.quantity,
        unitPrice: l.unitPrice,
        personalization: l.personalization ?? '',
        // As read, laid out under the product's options once they are in. The web shop's options no column takes stay
        // out: the server keeps them on the piece.
        choices: choiceSlots(
          [],
          [],
          l.choices.flatMap(({ field, option, value }) =>
            isChoiceField(field) ? [{ field, option, value }] : [],
          ),
        ),
        fontByImage: l.fontByImage,
      })),
    };
  }
}

/**
 * The values a slot's list offers: those of the option it picks under, or — for a plating of a product the web shop
 * sells in none — the tenant's own list ("Hazır seçenekler"), picked, never typed. None for a choice held under an option
 * the product no longer has, or under none: it has no list of its own.
 */
function listValues(
  slot: ChoiceSlot,
  variants: readonly CatalogVariant[],
  mappings: readonly VariantMappingDto[],
  platings: readonly string[],
): readonly string[] | undefined {
  if (slot.option === null)
    return slot.field === 'Plating' && !optionsOf(variants, mappings, 'Plating').length
      ? platings
      : undefined;
  return optionsOf(variants, mappings, slot.field).find((v) => v.name === slot.option)?.values;
}

/**
 * A repair's choices: a repair is a new piece, and the server checks each of its choices as a new pick. What has no list
 * to change it goes, and a list keeps only a value it offers, under its own option — the plating the piece came with
 * under another option, or one the web shop has since dropped, would be refused with nothing on the form to say why.
 * The tenant decides the rest anew.
 */
function anew(
  slots: readonly ChoiceSlot[],
  variants: readonly CatalogVariant[],
  mappings: readonly VariantMappingDto[],
  platings: readonly string[],
): ChoiceSlot[] {
  return slots.flatMap((slot) => {
    const values = listValues(slot, variants, mappings, platings);
    if (values === undefined) return [];
    const value = slot.value !== null && values.includes(slot.value) ? slot.value : null;
    return [
      !slot.original && value === slot.value
        ? slot
        : { field: slot.field, option: slot.option, value },
    ];
  });
}

/**
 * What the form draws for each of a piece's choices. A list holds its values ({@link listValues}) and the value the
 * piece holds there though the list has since dropped it; a column with one list reads under the column, one with two
 * under their options ("1. CHARM", "2. CHARM"). A choice with no list is shown as it is held, under its option or, with
 * none, its column.
 */
function choiceListsOf(
  line: LineDraft,
  mappings: readonly VariantMappingDto[],
  platings: readonly string[],
  t: TranslateFn,
): ChoiceList[] {
  const lists = line.choices.map((slot) =>
    listValues(slot, line.product.variants, mappings, platings),
  );
  return line.choices.map(({ field, option, value }, c) => {
    const values = lists[c];
    const column = t(`orderTracking.lineField.${field}`);
    if (!values) return { label: option ?? column, options: null };
    const alone = line.choices.filter((other, k) => other.field === field && lists[k]).length === 1;
    return {
      label: option === null || alone ? column : option,
      options: option === null ? listedOptions(values, value) : keptOptions(values, value),
    };
  });
}
