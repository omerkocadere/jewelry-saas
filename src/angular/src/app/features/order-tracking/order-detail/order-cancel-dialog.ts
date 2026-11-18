import { Component, inject, input, linkedSignal, model, output } from '@angular/core';
import { form, maxLength } from '@angular/forms/signals';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { Message } from 'primeng/message';
import { RadioButton } from 'primeng/radiobutton';
import { Textarea } from 'primeng/textarea';

/** The most a cancel's note holds — `TrackedOrder.CancelNoteMaxLength`. */
const CANCEL_NOTE_MAX_LENGTH = 1000;

/**
 * "Siparişi iptal et": the order is cancelled for one of the tenant's own reasons, picked from its list ("Hazır
 * seçenekler"), never typed — so the order list can filter by it and the report count it. Whatever the tenant wants to
 * add goes in the note, which is optional. The server refuses a reason the list does not hold (`CancelReasons`), and
 * the table refuses a cancelled order without one, so this dialog is the first of three places that ask.
 *
 * <p>A web order's cancel is the panel's alone: the dialog says it is still to be cancelled in ikas.</p>
 */
@Component({
  selector: 'app-order-cancel-dialog',
  imports: [AppDialog, FloatLabel, Message, RadioButton, SIGNAL_FORM, Textarea],
  template: `
    <app-dialog
      [(visible)]="visible"
      [title]="t('orderTracking.detail.cancelTitle')"
      icon="pi-times-circle"
      [busy]="cancelForm().submitting()"
      width="max-w-md"
      submitFor="orderCancelForm"
      [submitLabel]="t('orderTracking.detail.cancel')"
      submitIcon="pi-times-circle"
      submitSeverity="danger"
      [submitDisabled]="!draft().reason"
      [cancelLabel]="t('confirm.keepIt')"
    >
      <form id="orderCancelForm" [formRoot]="cancelForm" class="mt-2 flex flex-col gap-4">
        <p class="text-muted-color text-sm">{{ t('orderTracking.detail.cancelMessage') }}</p>
        @if (web()) {
          <p-message severity="warn">{{ t('orderTracking.web.cancelOnIkas') }}</p-message>
        }
        <fieldset class="flex flex-col gap-2">
          <legend class="mb-1 text-sm font-medium">
            {{ t('orderTracking.detail.cancelReason') }}
            <span aria-hidden="true">*</span>
          </legend>
          @for (reason of reasons(); track reason) {
            <div class="flex items-start gap-2">
              <p-radiobutton
                [inputId]="'ot-cancel-reason-' + $index"
                [value]="reason"
                [formField]="cancelForm.reason"
              />
              <label [for]="'ot-cancel-reason-' + $index" class="text-sm">{{ reason }}</label>
            </div>
          } @empty {
            <!-- The setup has not reached the drawer, or the owner's list is gone: nothing to pick, so nothing to cancel. -->
            <p class="text-muted-color text-sm">{{ t('orderTracking.cancel.noReasons') }}</p>
          }
          <app-field-error
            [field]="cancelForm.reason"
            [label]="t('orderTracking.detail.cancelReason')"
          />
        </fieldset>
        <div class="flex flex-col gap-1">
          <p-floatlabel variant="on">
            <textarea
              pTextarea
              id="ot-cancel-note"
              rows="2"
              [autoResize]="true"
              fluid
              [formField]="cancelForm.note"
            ></textarea>
            <label for="ot-cancel-note">{{ t('orderTracking.cancel.note') }}</label>
          </p-floatlabel>
          <app-field-error [field]="cancelForm.note" [label]="t('orderTracking.cancel.note')" />
        </div>
        <app-field-error [field]="cancelForm" />
      </form>
    </app-dialog>
  `,
})
export class OrderCancelDialog {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly orderId = input.required<number>();

  /** The tenant's cancel reasons, in the order its owner set them. */
  readonly reasons = input<readonly string[]>([]);

  /** A web order: its cancel here is still to be made in ikas, and the dialog says so. */
  readonly web = input(false);

  readonly saved = output<void>();

  /** Starts empty at each opening: the last order's reason is not this one's. */
  protected readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({ reason: '', note: '' }),
  });

  protected readonly cancelForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.reason);
      maxLength(path.note, CANCEL_NOTE_MAX_LENGTH);
    },
    {
      submission: {
        action: async (field) => {
          const id = this.orderId();
          const d = this.draft();
          const failure = await submitToApi(field, (o) =>
            this.api.cancelTrackedOrder(id, { reason: d.reason, note: d.note.trim() || null }, o),
          );
          if (failure) return failure;
          this.toast.success(this.t('orderTracking.detail.cancelled'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
