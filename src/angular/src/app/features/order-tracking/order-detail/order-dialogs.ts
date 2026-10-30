import { DatePipe } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  model,
  output,
  untracked,
} from '@angular/core';
import { disabled, form, maxLength } from '@angular/forms/signals';
import type { CallBackChoice, TrackedOrderDetailDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { requiredWhen, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { formatDay, parseDay, tenantDayOf } from '@shared/utils/date-range';
import { startOfToday } from 'date-fns';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { RadioButton } from 'primeng/radiobutton';
import { Textarea } from 'primeng/textarea';
import { DatePresets } from '../date-presets';

const text = (value: string): string | null => value.trim() || null;

/** A parcel as the server compares it: trimmed text, and each day as the tenant's day. */
interface ParcelDays {
  carrier: string | null;
  trackingNumber: string | null;
  shippedOn: string | null;
  deliveredOn: string | null;
  returnedOn: string | null;
}

const dayOf = (at: string | null): string | null => (at ? tenantDayOf(at) : null);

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
  imports: [AppDialog, DatePicker, DatePresets, FloatLabel, InputText, Message, SIGNAL_FORM],
  template: `
    <app-dialog
      [(visible)]="visible"
      [title]="t('orderTracking.shipment.title')"
      icon="pi-truck"
      [busy]="shipmentForm().submitting()"
      width="max-w-md"
      submitFor="orderShipmentForm"
      [submitLabel]="t('common.save')"
    >
      <form id="orderShipmentForm" [formRoot]="shipmentForm" class="mt-2 flex flex-col gap-4">
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <input pInputText id="ot-ship-carrier" fluid [formField]="shipmentForm.carrier" />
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
        <p-floatlabel variant="on">
          <!-- What happened to the parcel: between the order's day and today, and delivered no earlier than sent. -->
          <p-datepicker
            #shippedOn
            inputId="ot-ship-on"
            [formField]="shipmentForm.shippedOn"
            [minDate]="orderDay()"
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
      </form>
    </app-dialog>
  `,
})
export class OrderShipmentDialog {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();
  protected readonly today = startOfToday();

  readonly visible = model.required<boolean>();
  readonly order = input.required<TrackedOrderDetailDto>();
  readonly saved = output<void>();

  /** The tenant's day the order was placed: nothing happens to its parcel before it. */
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
        // The tenant ships its own orders by DHL: a typed order opens with it. A web order opens with its own carrier or
        // none — a prefilled one would differ from what it holds, and its save would mark it.
        carrier: order.carrier ?? (order.isManual ? 'DHL eCommerce' : ''),
        trackingNumber: order.order.trackingNumber ?? '',
        // Each day was stored as the tenant's midnight: the tenant's day, not the reader's clock's.
        shippedOn: order.shippedAt ? parseDay(tenantDayOf(order.shippedAt)) : (null as Date | null),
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
      shippedOn: dayOf(order.shippedAt),
      deliveredOn: dayOf(order.deliveredAt),
      returnedOn: dayOf(order.returnedAt),
    };
    return (Object.keys(sent) as (keyof ParcelDays)[]).some((key) => sent[key] !== held[key]);
  });

  protected readonly shipmentForm = form(
    this.draft,
    (path) => {
      maxLength(path.carrier, 100);
      maxLength(path.trackingNumber, 100);
      disabled(path.deliveredOn, { when: ({ valueOf }) => valueOf(path.returnedOn) !== null });
      disabled(path.returnedOn, { when: ({ valueOf }) => valueOf(path.deliveredOn) !== null });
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
