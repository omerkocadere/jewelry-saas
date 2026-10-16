import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { form, maxLength } from '@angular/forms/signals';
import type { OrderKind, TrackedOrderDetailDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { format, parseISO } from 'date-fns';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { SelectButton } from 'primeng/selectbutton';
import { Textarea } from 'primeng/textarea';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { labelled, ORDER_KINDS } from '../order-labels';

const day = (date: Date | null): string | null => (date ? format(date, 'yyyy-MM-dd') : null);
const text = (value: string): string | null => value.trim() || null;

/**
 * What the shop decides about any order — a web order's only editable part: a new sale or a resend, the
 * day it may not ship before, urgency, the shop's note and the payment note.
 */
@Component({
  selector: 'app-order-terms-dialog',
  imports: [
    AppDialog,
    DatePicker,
    FloatLabel,
    InputText,
    SelectButton,
    SIGNAL_FORM,
    Textarea,
    ToggleSwitch,
  ],
  template: `
    <app-dialog
      [(visible)]="visible"
      [title]="t('orderTracking.terms.title')"
      icon="pi-pencil"
      [busy]="termsForm().submitting()"
      width="max-w-lg"
      submitFor="orderTermsForm"
      [submitLabel]="t('common.save')"
    >
      <form id="orderTermsForm" [formRoot]="termsForm" class="mt-2 flex flex-col gap-4">
        <p-selectbutton
          [formField]="termsForm.kind"
          [options]="kindOptions()"
          optionLabel="label"
          optionValue="value"
          [allowEmpty]="false"
          [attr.aria-label]="t('orderTracking.field.kind')"
        />
        <p-floatlabel variant="on">
          <p-datepicker
            inputId="ot-terms-ship"
            [formField]="termsForm.specialShipDate"
            [showIcon]="true"
            [showClear]="true"
            dateFormat="dd.mm.yy"
            fluid
          />
          <label for="ot-terms-ship">{{ t('orderTracking.field.specialShipDate') }}</label>
        </p-floatlabel>
        <div class="flex items-center gap-2">
          <p-toggleswitch [formField]="termsForm.isUrgent" inputId="ot-terms-urgent" />
          <label for="ot-terms-urgent">{{ t('orderTracking.field.urgent') }}</label>
        </div>
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <input pInputText id="ot-terms-payment" fluid [formField]="termsForm.paymentNote" />
            <label for="ot-terms-payment">{{ t('orderTracking.field.paymentNote') }}</label>
          </p-floatlabel>
          <app-field-error
            [field]="termsForm.paymentNote"
            [label]="t('orderTracking.field.paymentNote')"
          />
        </div>
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <textarea
              pTextarea
              id="ot-terms-note"
              rows="3"
              [autoResize]="true"
              fluid
              [formField]="termsForm.note"
            ></textarea>
            <label for="ot-terms-note">{{ t('orderTracking.field.note') }}</label>
          </p-floatlabel>
          <app-field-error [field]="termsForm.note" [label]="t('orderTracking.field.note')" />
        </div>
        <app-field-error [field]="termsForm" />
      </form>
    </app-dialog>
  `,
})
export class OrderTermsDialog {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly order = input.required<TrackedOrderDetailDto>();
  readonly saved = output<void>();

  protected readonly kindOptions = computed(() => labelled(ORDER_KINDS, 'kind', this.t));

  private readonly draft = linkedSignal({
    source: () => ({ open: this.visible(), order: this.order().order }),
    computation: ({ order }) => ({
      kind: order.kind as OrderKind,
      specialShipDate: order.specialShipDate
        ? parseISO(order.specialShipDate)
        : (null as Date | null),
      isUrgent: order.isUrgent,
      note: order.note ?? '',
      paymentNote: order.paymentNote ?? '',
    }),
  });

  protected readonly termsForm = form(
    this.draft,
    (path) => {
      maxLength(path.note, 1000);
      maxLength(path.paymentNote, 1000);
    },
    {
      submission: {
        action: async (field) => {
          const id = this.order().order.id;
          const d = this.draft();
          const failure = await submitToApi(field, (o) =>
            this.api.updateTrackedOrderTerms(
              id,
              {
                id,
                kind: d.kind,
                specialShipDate: day(d.specialShipDate),
                isUrgent: d.isUrgent,
                note: text(d.note),
                paymentNote: text(d.paymentNote),
              },
              o,
            ),
          );
          if (failure) return failure;
          this.toast.success(this.t('orderTracking.terms.saved'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}

/** The shop called the customer: what was said, and when to call again. */
@Component({
  selector: 'app-order-call-dialog',
  imports: [AppDialog, DatePicker, FloatLabel, SIGNAL_FORM, Textarea],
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
        <p-floatlabel variant="on">
          <p-datepicker
            inputId="ot-call-back"
            [formField]="callForm.callBackOn"
            [showIcon]="true"
            [showClear]="true"
            dateFormat="dd.mm.yy"
            fluid
          />
          <label for="ot-call-back">{{ t('orderTracking.call.callBackOn') }}</label>
        </p-floatlabel>
        <app-field-error [field]="callForm" />
      </form>
    </app-dialog>
  `,
})
export class OrderCallDialog {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly orderId = input.required<number>();
  readonly saved = output<void>();

  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({ note: '', callBackOn: null as Date | null }),
  });

  protected readonly callForm = form(this.draft, (path) => maxLength(path.note, 1000), {
    submission: {
      action: async (field) => {
        const id = this.orderId();
        const d = this.draft();
        const failure = await submitToApi(field, (o) =>
          this.api.addTrackedOrderCall(
            id,
            { orderId: id, calledAt: null, note: text(d.note), callBackOn: day(d.callBackOn) },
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
  });
}

/** The parcel of an order typed in the panel, as the shop handed it to the carrier. */
@Component({
  selector: 'app-order-shipment-dialog',
  imports: [AppDialog, DatePicker, FloatLabel, InputText, SIGNAL_FORM],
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
          <p-datepicker
            inputId="ot-ship-on"
            [formField]="shipmentForm.shippedOn"
            [showIcon]="true"
            [showClear]="true"
            dateFormat="dd.mm.yy"
            fluid
          />
          <label for="ot-ship-on">{{ t('orderTracking.field.shippedOn') }}</label>
        </p-floatlabel>
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <p-datepicker
              inputId="ot-delivered-on"
              [formField]="shipmentForm.deliveredOn"
              [showIcon]="true"
              [showClear]="true"
              dateFormat="dd.mm.yy"
              fluid
            />
            <label for="ot-delivered-on">{{ t('orderTracking.field.deliveredOn') }}</label>
          </p-floatlabel>
          <app-field-error
            [field]="shipmentForm.deliveredOn"
            [label]="t('orderTracking.field.deliveredOn')"
          />
        </div>
        <app-field-error [field]="shipmentForm" />
      </form>
    </app-dialog>
  `,
})
export class OrderShipmentDialog {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly order = input.required<TrackedOrderDetailDto>();
  readonly saved = output<void>();

  private readonly draft = linkedSignal({
    source: () => ({ open: this.visible(), order: this.order() }),
    computation: ({ order }) => ({
      carrier: order.carrier ?? 'DHL eCommerce',
      trackingNumber: order.order.trackingNumber ?? '',
      shippedOn: order.shippedAt ? parseISO(order.shippedAt) : (null as Date | null),
      deliveredOn: order.deliveredAt ? parseISO(order.deliveredAt) : (null as Date | null),
    }),
  });

  protected readonly shipmentForm = form(
    this.draft,
    (path) => {
      maxLength(path.carrier, 100);
      maxLength(path.trackingNumber, 100);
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
                shippedOn: day(d.shippedOn),
                deliveredOn: day(d.deliveredOn),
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
