import { Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type {
  OrderPaymentMethod,
  OrderPaymentStatus,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, runBusy } from '@core/ui';
import { labelledOptions } from '@shared/utils/labelled-options';
import { Select } from 'primeng/select';
import { lastValueFrom } from 'rxjs';
import { ORDER_PAYMENT_STATUSES, PAYMENT_METHODS } from '../order-labels';

/** What the two controls show. */
interface Shown {
  method: OrderPaymentMethod | null;
  status: OrderPaymentStatus | null;
}

/**
 * How an order is paid and whether the money is in — "Havale bekleniyor", then "geldi" — changed where it is read and
 * saved as it is changed, like the terms beside it. Either channel: a web order so changed is marked "Güncellendi" by the
 * server, and ikas no longer writes its payment back.
 *
 * <p><b>Applied first, put back on failure</b>: the control shows the change at once; if the server refuses, the
 * interceptor says why and the control returns to what the order holds.</p>
 *
 * <p><b>Asked first on a web order not yet marked</b> ({@link confirmFirst}): there is no save button to put the
 * warning under, so the first change asks before it is sent. Declined, the control returns to what the order holds;
 * confirmed, the order is marked and nothing is asked again.</p>
 */
@Component({
  selector: 'app-order-payment-panel',
  imports: [FormsModule, Select],
  template: `
    @if (editable()) {
      <div class="flex flex-wrap gap-2">
        <p-select
          [ngModel]="shown().method"
          (ngModelChange)="setMethod($event)"
          [options]="methodOptions()"
          optionLabel="label"
          optionValue="value"
          [placeholder]="t('orderTracking.field.paymentMethod')"
          [ariaLabel]="t('orderTracking.field.paymentMethod')"
          [showClear]="true"
          [disabled]="locked()"
          class="min-w-44 flex-1"
        />
        <p-select
          [ngModel]="shown().status"
          (ngModelChange)="setStatus($event)"
          [options]="statusOptions()"
          optionLabel="label"
          optionValue="value"
          [placeholder]="t('orderTracking.field.paymentStatus')"
          [ariaLabel]="t('orderTracking.field.paymentStatus')"
          [showClear]="true"
          [disabled]="locked()"
          class="min-w-44 flex-1"
        />
      </div>
    } @else if (order().paymentMethod; as method) {
      {{ t('orderTracking.payment.' + method) }}
    } @else {
      <span class="text-muted-color">—</span>
    }
  `,
})
export class OrderPaymentPanel {
  private readonly api = inject(OrderTrackingService);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  readonly order = input.required<TrackedOrderListItemDto>();

  /** The payment may be changed here; otherwise its method is only shown. */
  readonly editable = input(false);

  /** A web order not yet marked "Güncellendi": a change marks it, so the shop is asked before it is sent. */
  readonly confirmFirst = input(false);

  /** The order is being read again — the last change is still on its way back. */
  readonly busy = input(false);

  /** A change was saved: the drawer reads the order again and tells the list. */
  readonly saved = output<void>();

  protected readonly methodOptions = computed(() =>
    labelledOptions(this.t, PAYMENT_METHODS, 'orderTracking.payment'),
  );
  protected readonly statusOptions = computed(() =>
    labelledOptions(this.t, ORDER_PAYMENT_STATUSES, 'orderTracking.paymentStatus'),
  );

  protected readonly shown = linkedSignal<TrackedOrderListItemDto, Shown>({
    source: this.order,
    computation: (order) => ({ method: order.paymentMethod, status: order.paymentStatus }),
  });

  private readonly saving = signal(false);

  /** A cancelled order is closed to change; every other waits for the last save to be read back. */
  protected readonly locked = computed(
    () => this.order().status === 'Cancelled' || this.saving() || this.busy(),
  );

  protected setMethod(method: OrderPaymentMethod | null): void {
    void this.save({ method });
  }

  protected setStatus(status: OrderPaymentStatus | null): void {
    void this.save({ status });
  }

  private async save(change: Partial<Shown>): Promise<void> {
    const before = this.shown();
    const next = { ...before, ...change };
    this.shown.set(next);
    const id = this.order().id;
    const send = () =>
      this.api.updateTrackedOrderPayment(id, {
        id,
        paymentMethod: next.method,
        paymentStatus: next.status,
      });

    if (this.confirmFirst()) {
      // The dialog sends it and keeps itself open on a refusal; however it is closed without a save, the controls go
      // back to what the order holds.
      this.confirm.confirmAction(send, {
        header: this.t('orderTracking.field.payment'),
        message: this.t('orderTracking.web.marksOnSave'),
        successMessage: this.t('orderTracking.payment.saved'),
        acceptLabel: this.t('common.save'),
        onSuccess: () => this.saved.emit(),
        onDismiss: () => this.shown.set(before),
      });
      return;
    }

    const sent = await runBusy(
      this.saving,
      () => lastValueFrom(send()),
      () => this.saved.emit(),
    );
    // The interceptor said what went wrong; the controls go back to what the order holds.
    if (!sent) this.shown.set(before);
  }
}
