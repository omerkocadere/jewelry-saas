import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import type {
  OrderPaymentMethod,
  OrderPaymentStatus,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, runBusy, ToastHelper } from '@core/ui';
import { labelledOptions } from '@shared/utils/labelled-options';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Select } from 'primeng/select';
import { lastValueFrom } from 'rxjs';
import { ORDER_PAYMENT_STATUSES, PAYMENT_METHODS } from '../order-labels';
import { OrderTrackingLookups } from '../order-tracking-lookups';

/** What the two controls show. */
interface Shown {
  method: OrderPaymentMethod | null;
  status: OrderPaymentStatus | null;
  /** "Kalan tahsilat" as typed, not yet sent; what the order holds until then. */
  remaining: number | null;
}

/**
 * How an order is paid and whether the money is in — "Havale bekleniyor", then "geldi" — changed where it is read and
 * saved as it is changed, like the terms beside it. Either channel: a web order whose method so changes is marked
 * "Güncellendi" by the server, and ikas no longer writes it back. Whether the money came is the tenant's own record, which
 * marks nothing.
 *
 * <p><b>Applied first, put back on failure</b>: the control shows the change at once; if the server refuses, the
 * interceptor says why and the control returns to what the order holds.</p>
 *
 * <p><b>Kalan tahsilat</b> — what DHL collects at the door — sits beside the method of a WhatsApp order paid by bank
 * transfer, while DHL's Excel is on. It is typed, so it is sent when the box is left, not on every digit; a figure the
 * server refuses (over the order's total) goes back to what the order holds, like the controls above it.</p>
 *
 * <p><b>Asked first on a web order not yet marked</b> ({@link confirmFirst}): there is no save button to put the
 * warning under, so the first change of the method asks before it is sent. Declined, the control returns to what the
 * order holds; confirmed, the order is marked and nothing is asked again.</p>
 */
@Component({
  selector: 'app-order-payment-panel',
  imports: [FloatLabel, FormsModule, InputNumber, Select],
  template: `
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
      @if (showsRemaining()) {
        <!-- What DHL collects at the door of a bank-transfer order: the Excel's figure is matched against it. -->
        <div class="flex w-full flex-col gap-1">
          <p-floatlabel variant="on">
            <p-inputnumber
              inputId="ot-payment-remaining"
              [ngModel]="shown().remaining"
              (ngModelChange)="setRemaining($event)"
              (onBlur)="commitRemaining()"
              (keydown.enter)="commitRemaining()"
              mode="currency"
              currency="TRY"
              [locale]="locale"
              [min]="0"
              [disabled]="locked()"
              fluid
            />
            <label for="ot-payment-remaining">{{
              t('orderTracking.field.remainingCollection')
            }}</label>
          </p-floatlabel>
          <small class="text-muted-color">{{
            t('orderTracking.field.remainingCollectionHint')
          }}</small>
        </div>
      }
    </div>
  `,
})
export class OrderPaymentPanel {
  private readonly api = inject(OrderTrackingService);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly toast = inject(ToastHelper);
  private readonly lookups = inject(OrderTrackingLookups);
  protected readonly t = injectT();
  protected readonly locale = inject(LOCALE_ID);

  readonly order = input.required<TrackedOrderListItemDto>();

  /** What is left to collect at the door, as the order holds it: 0 or more on a WhatsApp order paid by bank transfer, else none. */
  readonly remainingCollection = input<number | null>(null);

  /** A web order not yet marked "Güncellendi": a change of the method marks it, so the tenant is asked before it is sent. */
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

  protected readonly shown = linkedSignal<
    { order: TrackedOrderListItemDto; remaining: number | null },
    Shown
  >({
    source: () => ({ order: this.order(), remaining: this.remainingCollection() }),
    computation: ({ order, remaining }) => ({
      method: order.paymentMethod,
      status: order.paymentStatus,
      remaining,
    }),
  });

  /** A WhatsApp order paid by bank transfer holds a figure left to collect — web orders never do (the server refuses one). */
  private holdsRemaining(method: OrderPaymentMethod | null): boolean {
    return this.order().channel === 'WhatsApp' && method === 'BankTransfer';
  }

  /** The box is drawn while DHL's Excel is on, for an order that holds the figure. */
  protected readonly showsRemaining = computed(
    () => this.holdsRemaining(this.shown().method) && !!this.lookups.setup()?.dhl.on,
  );

  private readonly saving = signal(false);

  /** A cancelled order is closed to change; every other waits for the last save to be read back. */
  protected readonly locked = computed(
    () => this.order().status === 'Cancelled' || this.saving() || this.busy(),
  );

  // A transfer is taken to be the whole amount until the tenant says some is left.
  protected setMethod(method: OrderPaymentMethod | null): void {
    void this.save({ method, ...(method === 'BankTransfer' ? { remaining: 0 } : {}) });
  }

  protected setStatus(status: OrderPaymentStatus | null): void {
    void this.save({ status });
  }

  protected setRemaining(amount: number | null): void {
    this.shown.update((shown) => ({ ...shown, remaining: amount }));
  }

  /**
   * The box was left: a new figure is sent; a cleared or unchanged one goes back to what the order holds. One above the
   * order's total is told so and put back without asking — the server would refuse it as well (and stays the authority),
   * and a `[max]` on the box would clamp the figure to the total instead of saying anything.
   */
  protected commitRemaining(): void {
    // Enter and then the blur it causes: the first is on its way.
    if (this.saving()) return;
    const held = this.remainingCollection();
    const typed = this.shown().remaining;
    if (typed === null || typed === held) {
      this.setRemaining(held);
      return;
    }
    if (typed > this.order().total) {
      this.toast.error(this.t('orderTracking.error.remainingAboveTotal'));
      this.setRemaining(held);
      return;
    }
    void this.save({ remaining: typed }, { ...this.shown(), remaining: held });
  }

  /** @param before what the controls go back to if the change is not saved — what they showed, unless the box was typed in */
  private async save(change: Partial<Shown>, before: Shown = this.shown()): Promise<void> {
    const next = { ...this.shown(), ...change };
    this.shown.set(next);
    const id = this.order().id;
    const send = () =>
      this.api.updateTrackedOrderPayment(id, {
        id,
        paymentMethod: next.method,
        paymentStatus: next.status,
        // The server refuses one on any other order, and keeps what an order holds when none is sent.
        remainingCollection: this.holdsRemaining(next.method) ? (next.remaining ?? 0) : null,
      });

    if (this.confirmFirst() && 'method' in change) {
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
