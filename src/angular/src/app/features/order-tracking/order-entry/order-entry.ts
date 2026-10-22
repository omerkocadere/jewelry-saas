import { CurrencyPipe } from '@angular/common';
import { Component, computed, effect, inject, LOCALE_ID, signal, untracked } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { applyEach, disabled, form, maxLength } from '@angular/forms/signals';
import { ActivatedRoute, Router } from '@angular/router';
import type {
  AddressWarning,
  CatalogProductDto,
  CreateTrackedOrderCommand,
  OrderChannel,
  OrderKind,
  OrderPaymentMethod,
  ParsedAddress,
  TrackedOrderDetailDto,
  TrackedOrderLineRequest,
  TurkeyCity,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore } from '@core/state';
import { STICKY_CARD_FOOTER, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import {
  atLeast,
  requiredWhenTouched,
  SIGNAL_FORM,
  submitForBody,
  submitToApi,
} from '@shared/forms';
import { PhonePipe } from '@shared/phone';
import { LoadError, PageHeader } from '@shared/ui';
import { formatDay, parseDay } from '@shared/utils/date-range';
import { labelledOptions } from '@shared/utils/labelled-options';
import { startOfToday } from 'date-fns';
import { debounceTime, filter, fromEvent, lastValueFrom, merge } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import type { CardPassThrough } from 'primeng/types/card';
import { Checkbox } from 'primeng/checkbox';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Textarea } from 'primeng/textarea';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { DatePresets } from '../date-presets';
import {
  CHOICE_FIELDS,
  offered,
  ORDER_CHANNELS,
  ORDER_KINDS,
  PAYMENT_METHODS,
  type ChoiceField,
} from '../order-labels';
import { ProductPicker } from './product-picker/product-picker';

/** One piece as the form holds it: the product picked, and what to make it as. */
interface LineDraft {
  id: number | null;
  catalogProductId: number;
  product: Pick<CatalogProductDto, 'name' | 'thumbnailUrl' | 'personalizationPrompt' | 'variants'>;
  quantity: number | null;
  unitPrice: number | null;
  personalization: string;
  figure: string | null;
  chainType: string | null;
  size: string | null;
  /** Typed by hand when the product has no list of platings, so text rather than a choice. */
  plating: string;
  stoneStyle: string | null;
  designTemplate: string | null;
  fontByImage: boolean;
}

interface Draft {
  pasted: string;
  customerName: string;
  phone: string;
  city: string | null;
  district: string | null;
  addressLine: string;
  channel: OrderChannel;
  kind: OrderKind;
  specialShipDate: Date | null;
  isUrgent: boolean;
  paymentMethod: OrderPaymentMethod | null;
  paymentNote: string;
  shippingFee: number | null;
  giftNote: string;
  note: string;
  lines: LineDraft[];
}

const blank = (): Draft => ({
  pasted: '',
  customerName: '',
  phone: '',
  city: null,
  district: null,
  addressLine: '',
  channel: 'WhatsApp',
  kind: 'NewSale',
  specialShipDate: null,
  isUrgent: false,
  paymentMethod: null,
  paymentNote: '',
  shippingFee: 0,
  giftNote: '',
  note: '',
  lines: [],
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
 * <p>A web order's customer and pieces are the web shop's; editing one opens its own page instead.</p>
 */
@Component({
  selector: 'app-order-entry',
  imports: [
    ButtonDirective,
    Card,
    Checkbox,
    CurrencyPipe,
    DatePicker,
    DatePresets,
    FloatLabel,
    InputNumber,
    InputText,
    LoadError,
    Message,
    PageHeader,
    PhonePipe,
    ProductPicker,
    Select,
    SelectButton,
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
  protected readonly nav = inject(NavigationStore);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();
  protected readonly today = startOfToday();
  protected readonly orderCard = ORDER_CARD;

  /** The order being changed, or null for a new one. The route lets only a record id in. */
  protected readonly orderId = (() => {
    const id = inject(ActivatedRoute).snapshot.paramMap.get('id');
    return id === null ? null : Number(id);
  })();

  // ── what the form chooses from ───────────────────────────────────────────

  private readonly placesResource = rxResource({ stream: () => this.api.getTurkeyPlaces() });
  private readonly places = valueOr(this.placesResource, [] as TurkeyCity[]);
  private readonly setupResource = rxResource({ stream: () => this.api.getOrderTrackingSetup() });
  protected readonly setup = valueOr(this.setupResource, null);

  protected readonly cityOptions = computed(() => this.places().map((p) => p.city));
  protected readonly districtOptions = computed(() => {
    const city = this.draft().city;
    return this.places().find((p) => p.city === city)?.districts ?? [];
  });
  protected readonly channelOptions = computed(() =>
    labelledOptions(this.t, ORDER_CHANNELS, 'orderTracking.channel'),
  );
  protected readonly kindOptions = computed(() =>
    labelledOptions(this.t, ORDER_KINDS, 'orderTracking.kind'),
  );
  protected readonly paymentOptions = computed(() =>
    labelledOptions(this.t, PAYMENT_METHODS, 'orderTracking.payment'),
  );

  // ── the order being edited ───────────────────────────────────────────────

  private readonly existingResource = rxResource({
    params: () => this.orderId ?? undefined,
    // Suppressed: the page draws its own failure, with a retry.
    stream: ({ params }) => this.api.getTrackedOrder(params, suppressErrors()),
  });
  protected readonly loadFailed = computed(() => !!this.existingResource.error());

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
    () => this.orderId !== null && !this.existingResource.hasValue() && !this.loadFailed(),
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
      maxLength(path.pasted, 2000);
      maxLength(path.addressLine, 1000);
      atLeast(path.shippingFee, 0);
      applyEach(path.lines, (line) => {
        atLeast(line.quantity, 1);
        atLeast(line.unitPrice, 0);
        maxLength(line.personalization, 500);
      });
    },
    {
      submission: {
        action: async (field) => {
          const command = this.command();
          if (this.orderId === null) {
            const sent = await submitForBody(field, (o) => this.api.createTrackedOrder(command, o));
            if (sent.failure) return sent.failure;
            this.toast.success(this.t('orderTracking.entry.saved'));
            // The next chat is waiting: a clean form, at the top. `reset` clears what was touched too — a
            // blank form still counted as touched would show every required field red.
            field().reset(blank());
            this.forgetAsked();
            window.scrollTo({ top: 0 });
            return undefined;
          }

          const id = this.orderId;
          const failure = await submitToApi(field, (o) =>
            this.api.updateTrackedOrder(id, { ...command, id }, o),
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

  protected readonly total = computed(() => {
    const draft = this.draft();
    return (
      draft.lines.reduce((sum, l) => sum + (l.quantity ?? 0) * (l.unitPrice ?? 0), 0) +
      (draft.shippingFee ?? 0)
    );
  });

  constructor() {
    // The owner files the web shop's variant types on the settings page, which is a tab away: a tab coming back to
    // the front asks for the filing again, and the boxes below follow it.
    merge(fromEvent(document, 'visibilitychange'), fromEvent(window, 'focus'))
      .pipe(
        filter(() => !document.hidden),
        debounceTime(300),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.setupResource.reload());

    // An order typed earlier, into the form. A web order's pieces are the web shop's: back to the order.
    effect(() => {
      if (!this.existingResource.hasValue()) return;
      const detail = this.existingResource.value();
      untracked(() => {
        if (!detail.isManual) {
          void this.router.navigate(['/order-tracking'], {
            queryParams: { order: detail.order.id },
            replaceUrl: true,
          });
          return;
        }
        this.draft.set(OrderEntry.fromDetail(detail));
      });
    });

    // The pieces' products, once read: their values to pick from, and the web shop's prompt.
    effect(() => {
      if (!this.existingProducts.hasValue()) return;
      const products = new Map(this.existingProducts.value().items.map((p) => [p.id, p]));
      untracked(() =>
        this.draft.update((d) => ({
          ...d,
          lines: d.lines.map((l) => {
            const product = products.get(l.catalogProductId);
            return product ? { ...l, product } : l;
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
    const places = this.places();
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
      const fresh = OrderEntry.lineFor(product);
      if (index === null) {
        lines.push(fresh);
      } else {
        // Another product, the same piece: what to write and how many stay; the choices are the new product's.
        lines[index] = {
          ...fresh,
          id: lines[index].id,
          quantity: lines[index].quantity,
          personalization: lines[index].personalization,
          fontByImage: lines[index].fontByImage,
        };
      }
      return { ...d, lines };
    });
  }

  protected removeLine(index: number): void {
    this.draft.update((d) => ({ ...d, lines: d.lines.filter((_, i) => i !== index) }));
  }

  /** The values a line's product offers for one column — a list to pick from, or none (then no box). */
  protected choices(index: number, field: ChoiceField): string[] {
    const line = this.draft().lines[index];
    return line ? offered(line.product.variants, this.setup()?.mappings ?? [], field) : [];
  }

  /** Each column a product may offer a list for, with the line's member that holds it. */
  protected readonly choiceFields = CHOICE_FIELDS.map((field) => ({
    field,
    key: (field.charAt(0).toLowerCase() + field.slice(1)) as Uncapitalize<ChoiceField>,
  }));

  protected retryLoad(): void {
    this.existingResource.reload();
  }

  // ── to and from the wire ─────────────────────────────────────────────────

  private command(): CreateTrackedOrderCommand {
    const d = this.draft();
    return {
      channel: d.channel,
      kind: d.kind,
      customerName: d.customerName.trim(),
      phone: d.phone.trim(),
      city: d.city ?? '',
      district: d.district ?? '',
      addressLine: d.addressLine.trim(),
      paymentMethod: d.paymentMethod,
      paymentNote: text(d.paymentNote),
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
        figure: l.figure,
        chainType: l.chainType,
        size: l.size,
        plating: text(l.plating),
        stoneStyle: l.stoneStyle,
        designTemplate: l.designTemplate,
        fontByImage: l.fontByImage,
      })),
    };
  }

  private static lineFor(product: CatalogProductDto): LineDraft {
    return {
      id: null,
      catalogProductId: product.id,
      product,
      quantity: 1,
      unitPrice: product.price ?? 0,
      personalization: '',
      figure: null,
      chainType: null,
      size: null,
      plating: '',
      stoneStyle: null,
      designTemplate: null,
      fontByImage: false,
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
      channel: o.channel,
      kind: o.kind,
      specialShipDate: o.specialShipDate ? parseDay(o.specialShipDate) : null,
      isUrgent: o.isUrgent,
      paymentMethod: o.paymentMethod,
      paymentNote: o.paymentNote ?? '',
      shippingFee: detail.shippingFee,
      giftNote: detail.giftNote ?? '',
      note: o.note ?? '',
      lines: o.lines
        .filter((l) => l.catalogProductId !== null)
        .map((l) => ({
          id: l.id,
          catalogProductId: l.catalogProductId!,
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
          figure: l.figure,
          chainType: l.chainType,
          size: l.size,
          plating: l.plating ?? '',
          stoneStyle: l.stoneStyle,
          designTemplate: l.designTemplate,
          fontByImage: l.fontByImage,
        })),
    };
  }
}
