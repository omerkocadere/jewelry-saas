import { Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type {
  OrderPaymentMethod,
  OrderPaymentStatus,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { runBusy } from '@core/ui';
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
 * How a WhatsApp order is paid and whether the money is in — "Havale bekleniyor", then "geldi" — changed where it is
 * read and saved as it is changed, like the terms beside it. A web order's payment is the web shop's: its method is
 * shown, and nothing is offered to change.
 *
 * <p><b>Applied first, put back on failure</b>: the control shows the change at once; if the server refuses, the
 * interceptor says why and the control returns to what the order holds.</p>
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
  protected readonly t = injectT();

  readonly order = input.required<TrackedOrderListItemDto>();

  /** A WhatsApp order — the panel's own; a web order's payment is the web shop's. */
  readonly editable = input(false);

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
    const sent = await runBusy(
      this.saving,
      () =>
        lastValueFrom(
          this.api.updateTrackedOrderPayment(id, {
            id,
            paymentMethod: next.method,
            paymentStatus: next.status,
          }),
        ),
      () => this.saved.emit(),
    );
    // The interceptor said what went wrong; the controls go back to what the order holds.
    if (!sent) this.shown.set(before);
  }
}
