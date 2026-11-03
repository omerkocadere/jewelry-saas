import { DatePipe, formatDate } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  LOCALE_ID,
  linkedSignal,
  model,
  output,
  untracked,
} from '@angular/core';
import { disabled, form, maxLength } from '@angular/forms/signals';
import type { CallBackChoice, TrackedOrderDetailDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { requiredWhen, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { formatDay, parseDay, tenantDayOf } from '@shared/utils/date-range';
import { startOfToday } from 'date-fns';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { RadioButton } from 'primeng/radiobutton';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { DatePresets } from '../date-presets';
import { carrierDay } from '../dhl-labels';
import { CARRIERS, DEFAULT_CARRIER, parcelHasLeft } from '../order-labels';

const text = (value: string | null): string | null => value?.trim() || null;

/** A parcel as the server compares it: trimmed text, and each day as the tenant's day. */
interface ParcelDays {
  carrier: string | null;
  trackingNumber: string | null;
  shippedOn: string | null;
  deliveredOn: string | null;
  returnedOn: string | null;
}

const dayOf = (at: string | null): string | null => (at ? tenantDayOf(at) : null);

/** The tenant's today as a picker holds it — not the reader's clock's day, which west of Istanbul is yesterday. */
const tenantToday = (): Date => parseDay(tenantDayOf(new Date().toISOString()));

/** The order holds something of a parcel: a carrier, a tracking number, or any of its days. */
const holdsParcel = (order: TrackedOrderDetailDto): boolean =>
  [
    order.carrier,
    order.order.trackingNumber,
    order.order.shippedAt,
    order.deliveredAt,
    order.returnedAt,
  ].some(Boolean);

/**
 * ikas says the parcel has left — shipped, delivered or returned — and the order holds no ship day: the day is ikas's to
 * give, and the tenant putting the carrier right has none to type. The server reads the same
 * (`RecordTrackedOrderShipmentCommandValidator`).
 */
const ikasHoldsTheShipDay = (order: TrackedOrderDetailDto): boolean =>
  !order.isManual &&
  !order.order.shippedAt &&
  (order.order.channelStatus === 'Shipped' ||
    order.order.channelStatus === 'Delivered' ||
    order.order.channelStatus === 'Returned');

/**
 * The order holds no parcel and is still the tenant's to hand over: "Kargo bilgisi" opens on today, since the day it is
 * opened on is the day the parcel goes unless the tenant says otherwise. A parcel the order holds — a carrier alone too —
 * opens as it is, so a day cleared and saved stays cleared. An order delivered or returned with no day behind it (ikas's
 * word) is no parcel to hand over, and opens as it is.
 */
const handsOverToday = (order: TrackedOrderDetailDto): boolean =>
  !holdsParcel(order) && (order.order.status === 'Open' || order.order.status === 'Shipped');

/** What the call window sends for each of its choices. */
const CHOICE = { done: 'Done', keep: 'Keep', set: 'Set' } as const satisfies Record<
  string,
  CallBackChoice
>;
type After = keyof typeof CHOICE;

/**
 * The tenant called the customer: what was said, and what becomes of the order's call-back. With none set the choices are
 * "Aradım, iş bitti" and "Tekrar ara"; with one, "Aynı kalsın" joins them and is pre-selected — a call that only adds a
 * note never types the day again, and never closes a call-back by forgetting to say so.
 */
@Component({
  selector: 'app-order-call-dialog',
  imports: [
    AppDialog,
    DatePicker,
    DatePipe,
    DatePresets,
    FloatLabel,
    RadioButton,
    SIGNAL_FORM,
    Textarea,
  ],
  template: `
    <app-dialog
      [(visible)]="visible"
      [title]="t('orderTracking.call.title')"
      icon="pi-phone"
      [busy]="callForm().submitting()"
      width="max-w-md"
      submitFor="orderCallForm"
      [submitLabel]="t('common.save')"
    >
      <form id="orderCallForm" [formRoot]="callForm" class="mt-2 flex flex-col gap-4">
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <textarea
              pTextarea
              id="ot-call-note"
              rows="3"
              [autoResize]="true"
              fluid
              [formField]="callForm.note"
            ></textarea>
            <label for="ot-call-note">{{ t('orderTracking.call.note') }}</label>
          </p-floatlabel>
          <app-field-error [field]="callForm.note" [label]="t('orderTracking.call.note')" />
        </div>
        <fieldset class="flex flex-col gap-2">
          <legend class="mb-1 text-sm font-medium">{{ t('orderTracking.call.after') }}</legend>
          @for (choice of choices(); track choice) {
            <div class="flex items-start gap-2">
              <p-radiobutton
                [inputId]="'ot-call-after-' + choice"
                [value]="choice"
                [formField]="callForm.after"
              />
              <label [for]="'ot-call-after-' + choice" class="flex flex-col text-sm">
                @switch (choice) {
                  @case ('done') {
                    <span>{{ t('orderTracking.call.afterDone') }}</span>
                    <span class="text-muted-color">{{
                      t('orderTracking.call.afterDoneHint')
                    }}</span>
                  }
                  @case ('keep') {
                    <span>{{
                      t('orderTracking.call.afterKeep', {
                        date: (callBackOn() | date: 'dd.MM.yyyy'),
                      })
                    }}</span>
                    <span class="text-muted-color">{{
                      t('orderTracking.call.afterKeepHint')
                    }}</span>
                  }
                  @case ('set') {
                    <span>{{
                      hasDay()
                        ? t('orderTracking.call.afterSetMove')
                        : t('orderTracking.call.afterSetNew')
                    }}</span>
                  }
                }
              </label>
            </div>
          }
        </fieldset>
        @if (draft().after === 'set') {
          <div class="flex flex-col gap-1">
            <p-floatlabel variant="on">
              <!-- A call back is a day to come: never one already gone. -->
              <p-datepicker
                #callBack
                inputId="ot-call-back"
                [formField]="callForm.callBackOn"
                [minDate]="today"
                [showIcon]="true"
                [showClear]="true"
                [showButtonBar]="true"
                fluid
              >
                <ng-template #buttonbar>
                  <app-date-presets [picker]="callBack" [days]="[0, 1, 3, 7]" />
                </ng-template>
              </p-datepicker>
              <label for="ot-call-back">{{ t('orderTracking.call.callBackOn') }}</label>
            </p-floatlabel>
            <app-field-error
              [field]="callForm.callBackOn"
              [label]="t('orderTracking.call.callBackOn')"
            />
          </div>
        }
        <app-field-error [field]="callForm" />
      </form>
    </app-dialog>
  `,
})
export class OrderCallDialog {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();
  protected readonly today = startOfToday();

  readonly visible = model.required<boolean>();
  readonly orderId = input.required<number>();

  /** The order's call-back day now, `yyyy-MM-dd` — null with none. */
  readonly callBackOn = input<string | null>(null);
  readonly saved = output<void>();

  protected readonly hasDay = computed(() => this.callBackOn() !== null);
  protected readonly choices = computed<After[]>(() =>
    this.hasDay() ? ['done', 'keep', 'set'] : ['done', 'set'],
  );

  protected readonly draft = linkedSignal({
    source: () => ({ visible: this.visible(), hasDay: this.hasDay() }),
    computation: (source) => ({
      note: '',
      after: (source.hasDay ? 'keep' : 'done') as After,
      callBackOn: null as Date | null,
    }),
  });

  protected readonly callForm = form(
    this.draft,
    (path) => {
      maxLength(path.note, 1000);
      requiredWhen(path.callBackOn, () => this.draft().after === 'set', 'required');
    },
    {
      submission: {
        action: async (field) => {
          const id = this.orderId();
          const d = this.draft();
          const failure = await submitToApi(field, (o) =>
            this.api.addTrackedOrderCall(
              id,
              {
                orderId: id,
                note: text(d.note),
                after: CHOICE[d.after],
                callBackOn: d.after === 'set' ? (formatDay(d.callBackOn) ?? null) : null,
              },
              o,
            ),
          );
          if (failure) return failure;
          this.toast.success(this.t('orderTracking.call.saved'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}

/**
 * The day to call the customer again, set or moved without logging a call — the order's one call-back, in place — with a
 * line on why, if there is one. The note is the day's: saved with it, and gone when the day is.
 */
@Component({
  selector: 'app-order-call-back-dialog',
  imports: [AppDialog, DatePicker, DatePresets, FloatLabel, SIGNAL_FORM, Textarea],
  template: `
    <app-dialog
      [(visible)]="visible"
      [title]="t('orderTracking.call.dayTitle')"
      icon="pi-calendar"
      [busy]="dayForm().submitting()"
      width="max-w-sm"
      submitFor="orderCallBackForm"
      [submitLabel]="t('common.save')"
    >
      <form id="orderCallBackForm" [formRoot]="dayForm" class="mt-2 flex flex-col gap-4">
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <!-- A call back is a day to come: never one already gone. -->
            <p-datepicker
              #callBackDay
              inputId="ot-call-back-day"
              [formField]="dayForm.callBackOn"
              [minDate]="today"
              [showIcon]="true"
              [showButtonBar]="true"
              fluid
            >
              <ng-template #buttonbar>
                <app-date-presets [picker]="callBackDay" [days]="[0, 1, 3, 7]" />
              </ng-template>
            </p-datepicker>
            <label for="ot-call-back-day">{{ t('orderTracking.call.callBackOn') }}</label>
          </p-floatlabel>
          <app-field-error
            [field]="dayForm.callBackOn"
            [label]="t('orderTracking.call.callBackOn')"
          />
        </div>
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <textarea
              pTextarea
              id="ot-call-back-note"
              rows="2"
              [autoResize]="true"
              fluid
              [formField]="dayForm.note"
            ></textarea>
            <label for="ot-call-back-note">{{ t('orderTracking.call.dayNote') }}</label>
          </p-floatlabel>
          <app-field-error [field]="dayForm.note" [label]="t('orderTracking.call.dayNote')" />
        </div>
        <app-field-error [field]="dayForm" />
      </form>
    </app-dialog>
  `,
})
export class OrderCallBackDialog {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();
  protected readonly today = startOfToday();

  readonly visible = model.required<boolean>();
  readonly orderId = input.required<number>();

  /** The order's call-back day now, `yyyy-MM-dd` — null with none: the box opens on it. */
  readonly callBackOn = input<string | null>(null);

  /** The note beside that day now — the box opens on it too, so saving a new day keeps the words unless they are changed. */
  readonly callBackNote = input<string | null>(null);
  readonly saved = output<void>();

  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => {
      const day = untracked(this.callBackOn);
      return {
        callBackOn: day ? parseDay(day) : (null as Date | null),
        note: untracked(this.callBackNote) ?? '',
      };
    },
  });

  protected readonly dayForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.callBackOn);
      maxLength(path.note, 300);
    },
    {
      submission: {
        action: async (field) => {
          const id = this.orderId();
          const d = this.draft();
          const day = formatDay(d.callBackOn) ?? '';
          const failure = await submitToApi(field, (o) =>
            this.api.setTrackedOrderCallBack(id, { id, callBackOn: day, note: text(d.note) }, o),
          );
          if (failure) return failure;
          this.toast.success(this.t('orderTracking.call.daySaved'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}

/**
 * The parcel of an order, as the tenant handed it to the carrier — either channel. On a web order not yet marked, a save
 * that changes the parcel marks it "Güncellendi" (the server does), and the dialog says so before, once something
 * differs from what the order holds.
 */
@Component({
  selector: 'app-order-shipment-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    DatePicker,
    DatePresets,
    FloatLabel,
    InputText,
    Message,
    Select,
    SIGNAL_FORM,
  ],
  template: `
    <app-dialog
      [(visible)]="visible"
      [title]="t('orderTracking.shipment.title')"
      icon="pi-truck"
      [busy]="shipmentForm().submitting()"
      width="max-w-md"
      [submitFor]="locked() ? undefined : 'orderShipmentForm'"
      [submitLabel]="locked() ? undefined : t('common.save')"
    >
      <form id="orderShipmentForm" [formRoot]="shipmentForm" class="mt-2 flex flex-col gap-4">
        @if (locked()) {
          <!-- The export wrote this parcel: the boxes below are what DHL said, read-only. The one action is the match's
               removal, which sets the order back to where it stood before the parcel. -->
          <p-message severity="info" size="small" data-testid="dhl-locked">
            <span class="flex flex-col gap-1">
              <b>{{ lockedNote() }}</b>
              <span>{{ t('orderTracking.dhl.lockedHint') }}</span>
            </span>
          </p-message>
        }
        @if (suggests()) {
          <p-message severity="info" size="small">{{ t('orderTracking.shipment.suggested') }}</p-message>
        }
        <div class="flex flex-col gap-1">
          <!-- The tenant's carriers to pick from; editable, since ikas's own carrier — or one not listed — is typed. -->
          <p-floatlabel variant="on">
            <p-select
              inputId="ot-ship-carrier"
              [formField]="shipmentForm.carrier"
              [options]="carriers"
              [editable]="true"
              fluid
            />
            <label for="ot-ship-carrier">{{ t('orderTracking.field.carrier') }}</label>
          </p-floatlabel>
          <app-field-error
            [field]="shipmentForm.carrier"
            [label]="t('orderTracking.field.carrier')"
          />
        </div>
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <input pInputText id="ot-ship-number" fluid [formField]="shipmentForm.trackingNumber" />
            <label for="ot-ship-number">{{ t('orderTracking.field.trackingNumber') }}</label>
          </p-floatlabel>
          <app-field-error
            [field]="shipmentForm.trackingNumber"
            [label]="t('orderTracking.field.trackingNumber')"
          />
        </div>
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <!-- The day the parcel went: any day up to today — one before the order was typed too, since an order is often
                 typed after its parcel went. It opens on today for an order holding no parcel, and as saved for any other.
                 A carrier or a tracking number needs it, unless the parcel has another day or ikas holds it. Delivered and
                 returned come after it. -->
            <p-datepicker
              #shippedOn
              inputId="ot-ship-on"
              [formField]="shipmentForm.shippedOn"
              [maxDate]="today"
              [showIcon]="true"
              [showClear]="true"
              [showButtonBar]="true"
              fluid
            >
              <ng-template #buttonbar>
                <app-date-presets [picker]="shippedOn" [days]="[0, -1, -2]" />
              </ng-template>
            </p-datepicker>
            <label for="ot-ship-on">{{ t('orderTracking.field.shippedOn') }}</label>
          </p-floatlabel>
          <app-field-error
            [field]="shipmentForm.shippedOn"
            [label]="t('orderTracking.field.shippedOn')"
          />
        </div>
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <p-datepicker
              #deliveredOn
              inputId="ot-delivered-on"
              [formField]="shipmentForm.deliveredOn"
              [minDate]="arrivesFrom()"
              [maxDate]="today"
              [showIcon]="true"
              [showClear]="true"
              [showButtonBar]="true"
              fluid
            >
              <ng-template #buttonbar>
                <app-date-presets [picker]="deliveredOn" [days]="[0, -1, -2]" />
              </ng-template>
            </p-datepicker>
            <label for="ot-delivered-on">{{ t('orderTracking.field.deliveredOn') }}</label>
          </p-floatlabel>
          <app-field-error
            [field]="shipmentForm.deliveredOn"
            [label]="t('orderTracking.field.deliveredOn')"
          />
        </div>
        <!-- A parcel that came back was not delivered: either day locks the other while it is set. -->
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <p-datepicker
              #returnedOn
              inputId="ot-returned-on"
              [formField]="shipmentForm.returnedOn"
              [minDate]="arrivesFrom()"
              [maxDate]="today"
              [showIcon]="true"
              [showClear]="true"
              [showButtonBar]="true"
              fluid
            >
              <ng-template #buttonbar>
                <app-date-presets [picker]="returnedOn" [days]="[0, -1, -2]" />
              </ng-template>
            </p-datepicker>
            <label for="ot-returned-on">{{ t('orderTracking.field.returnedOn') }}</label>
          </p-floatlabel>
          <app-field-error
            [field]="shipmentForm.returnedOn"
            [label]="t('orderTracking.field.returnedOn')"
          />
        </div>
        <app-field-error [field]="shipmentForm" />
        <!-- Right above the save: the standard footer has no room under its button. -->
        @if (warnsOfMark()) {
          <p-message severity="warn" size="small">{{
            t('orderTracking.web.marksOnSave')
          }}</p-message>
        }
        <!-- A parcel typed by mistake is taken out whole — every field, and the "Kargoda" it set — in one tap, not field
             by field. -->
        @if (locked()) {
          <button
            pButton
            type="button"
            severity="danger"
            [outlined]="true"
            class="self-start"
            [disabled]="shipmentForm().submitting()"
            (click)="untieParcel()"
          >
            <i class="pi pi-link" aria-hidden="true"></i>
            {{ t('orderTracking.dhl.untie') }}
          </button>
        } @else if (canRemove()) {
          <button
            pButton
            type="button"
            severity="danger"
            [text]="true"
            class="self-start"
            [disabled]="shipmentForm().submitting()"
            (click)="removeParcel()"
          >
            <i class="pi pi-times-circle" aria-hidden="true"></i>
            {{ t('orderTracking.shipment.remove') }}
          </button>
        }
      </form>
    </app-dialog>
  `,
})
export class OrderShipmentDialog {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();
  protected readonly today = startOfToday();
  /** A copy: the select's `options` is a mutable array, and the list itself is a constant. */
  protected readonly carriers = [...CARRIERS];

  readonly visible = model.required<boolean>();
  readonly order = input.required<TrackedOrderDetailDto>();
  readonly saved = output<void>();

  /**
   * The export wrote this order's parcel: DHL owns it, so no box takes a hand's edit, and the way out is the match's
   * removal ({@link untieParcel}). The server refuses the edit as well.
   */
  protected readonly locked = computed(() => this.order().order.dhlParcelId != null);

  /** "DHL'den geldi · 2 Kas yüklemesi": the tenant's day the export's state was read. */
  protected readonly lockedNote = computed(() => {
    const at = this.order().order.carrierStatusAt;
    return at
      ? this.t('orderTracking.dhl.lockedNote', {
          day: formatDate(carrierDay(at), 'd MMM', this.locale),
        })
      : this.t('orderTracking.dhl.fromDhl');
  });

  /** The tenant's day the order was placed: with no shipped day written, nothing arrives or comes back before it. */
  protected readonly orderDay = computed(() => parseDay(tenantDayOf(this.order().order.orderedAt)));

  /** The first day a parcel can arrive or come back: the day it left, or — none written — the order's. */
  protected readonly arrivesFrom = computed(() => this.draft().shippedOn ?? this.orderDay());

  /**
   * Each opening starts from the parcel as the order holds it — and only the opening: the order is read
   * again after a change in the drawer behind (a stage, urgency), and a tracking number half typed stays.
   */
  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => {
      const order = untracked(this.order);
      return {
        // The tenant ships by DHL: an order holding no carrier opens with it, like the day with today. A web order keeps
        // the carrier ikas gave it, and one delivered or returned with no parcel behind it (ikas's word) opens as it is —
        // a prefill there would differ from what it holds, and its save would mark it.
        carrier: order.carrier ?? (order.isManual || handsOverToday(order) ? DEFAULT_CARRIER : ''),
        trackingNumber: order.order.trackingNumber ?? '',
        // Each day was stored as the tenant's midnight: the tenant's day, not the reader's clock's. An order holding no
        // parcel opens on today (`handsOverToday`).
        shippedOn: order.order.shippedAt
          ? parseDay(tenantDayOf(order.order.shippedAt))
          : handsOverToday(order)
            ? tenantToday()
            : (null as Date | null),
        deliveredOn: order.deliveredAt
          ? parseDay(tenantDayOf(order.deliveredAt))
          : (null as Date | null),
        returnedOn: order.returnedAt
          ? parseDay(tenantDayOf(order.returnedAt))
          : (null as Date | null),
      };
    },
  });

  /**
   * The save is about to mark a web order that was not marked: the parcel as it would be sent differs from the one the
   * order holds — compared as the server does, so a box typed back to what it was, or a space, says nothing.
   */
  protected readonly warnsOfMark = computed(() => {
    const order = this.order();
    if (order.isManual || order.order.markedUpdatedAt) return false;
    const d = this.draft();
    const sent: ParcelDays = {
      carrier: text(d.carrier),
      trackingNumber: text(d.trackingNumber),
      shippedOn: formatDay(d.shippedOn) ?? null,
      deliveredOn: formatDay(d.deliveredOn) ?? null,
      returnedOn: formatDay(d.returnedOn) ?? null,
    };
    const held: ParcelDays = {
      carrier: order.carrier,
      trackingNumber: order.order.trackingNumber,
      shippedOn: dayOf(order.order.shippedAt),
      deliveredOn: dayOf(order.deliveredAt),
      returnedOn: dayOf(order.returnedAt),
    };
    return (Object.keys(sent) as (keyof ParcelDays)[]).some((key) => sent[key] !== held[key]);
  });

  /**
   * The order holds a parcel to take out. Not one of ikas's: while the web shop says the parcel has left, its next turn
   * would fill every field the panel emptied, so the way back is in ikas.
   */
  protected readonly canRemove = computed(() => {
    const order = this.order();
    return holdsParcel(order) && (order.isManual || !parcelHasLeft(order.order.channelStatus));
  });

  /**
   * A carrier or a tracking number with no day at all — not the day it left, nor one it arrived or came back — is no
   * parcel yet: the ship day is asked for, as the server asks it. A delivery or a return alone is enough, and so is an
   * ikas parcel with no ship day (`ikasHoldsTheShipDay`). With nothing in the boxes the save is "Kargo bilgisini kaldır".
   */
  protected readonly needsShipDay = computed(() => {
    const d = this.draft();
    return (
      (!!text(d.carrier) || !!text(d.trackingNumber)) &&
      !d.shippedOn &&
      !d.deliveredOn &&
      !d.returnedOn &&
      !ikasHoldsTheShipDay(this.order())
    );
  });

  /**
   * The order holds no parcel, so whatever the boxes show — DHL, today — is a suggestion and nothing is saved until the
   * tenant saves. Said on the dialog: otherwise a parcel just removed seems to be still there, with no way to remove it
   * again (nothing is held to remove).
   */
  protected readonly suggests = computed(() => {
    const order = this.order();
    return !holdsParcel(order) && (order.isManual || handsOverToday(order));
  });

  /**
   * "Kargo bilgisini kaldır": the parcel saved with nothing in it, which the server reads as the order never shipped — it
   * goes back to "Hazırlanıyor" with its parcel gone. Asked first: it takes every field, not one.
   */
  /**
   * "Eşleşmeyi kaldır": the parcel leaves the order (each tied order goes back to where it stood before it) and returns
   * to the waiting list. Asked first, as the removal of any parcel is.
   */
  protected untieParcel(): void {
    const parcelId = this.order().order.dhlParcelId;
    if (parcelId == null) return;
    this.confirm.confirmRemove(() => this.api.untieDhlParcel(parcelId), {
      header: this.t('orderTracking.dhl.untie'),
      message: this.t('orderTracking.dhl.untieMessage'),
      acceptLabel: this.t('orderTracking.dhl.untie'),
      successMessage: this.t('orderTracking.dhl.untied'),
      onSuccess: () => {
        this.visible.set(false);
        this.saved.emit();
      },
    });
  }

  protected removeParcel(): void {
    const id = this.order().order.id;
    this.confirm.confirmRemove(
      () =>
        this.api.recordTrackedOrderShipment(id, {
          orderId: id,
          carrier: null,
          trackingNumber: null,
          shippedOn: null,
          deliveredOn: null,
          returnedOn: null,
        }),
      {
        header: this.t('orderTracking.shipment.remove'),
        message: this.t('orderTracking.shipment.removeMessage'),
        acceptLabel: this.t('orderTracking.shipment.remove'),
        successMessage: this.t('orderTracking.shipment.removed'),
        onSuccess: () => {
          this.visible.set(false);
          this.saved.emit();
        },
      },
    );
  }

  protected readonly shipmentForm = form(
    this.draft,
    (path) => {
      maxLength(path.carrier, 100);
      maxLength(path.trackingNumber, 100);
      requiredWhen(path.shippedOn, () => this.needsShipDay(), 'shipDayRequired');
      // DHL's parcel is read-only whole: nothing the tenant types lands on it.
      disabled(path.carrier, { when: () => this.locked() });
      disabled(path.trackingNumber, { when: () => this.locked() });
      disabled(path.shippedOn, { when: () => this.locked() });
      disabled(path.deliveredOn, {
        when: ({ valueOf }) => this.locked() || valueOf(path.returnedOn) !== null,
      });
      disabled(path.returnedOn, {
        when: ({ valueOf }) => this.locked() || valueOf(path.deliveredOn) !== null,
      });
    },
    {
      submission: {
        action: async (field) => {
          const id = this.order().order.id;
          const d = this.draft();
          const failure = await submitToApi(field, (o) =>
            this.api.recordTrackedOrderShipment(
              id,
              {
                orderId: id,
                carrier: text(d.carrier),
                trackingNumber: text(d.trackingNumber),
                shippedOn: formatDay(d.shippedOn) ?? null,
                deliveredOn: formatDay(d.deliveredOn) ?? null,
                returnedOn: formatDay(d.returnedOn) ?? null,
              },
              o,
            ),
          );
          if (failure) return failure;
          this.toast.success(this.t('orderTracking.shipment.saved'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
