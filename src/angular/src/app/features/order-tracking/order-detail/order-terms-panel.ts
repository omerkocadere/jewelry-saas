import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { TrackedOrderListItemDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, runBusy } from '@core/ui';
import { Explain } from '@shared/ui';
import { formatDay, parseDay } from '@shared/utils/date-range';
import { startOfToday } from 'date-fns';
import { DatePicker } from 'primeng/datepicker';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { lastValueFrom, type Observable } from 'rxjs';
import { DatePresets } from '../date-presets';
import { termsBody } from './order-terms-body';

/** What the controls show: the order's ship-after day, whether it is urgent, and whether it is marked "Güncellendi". */
interface Shown {
  shipAfter: Date | null;
  urgent: boolean;
  marked: boolean;
}

/**
 * How an order is to be handled — the day it may not ship before,
 * urgency — each changed where it is read and saved as it is changed, the way a piece's stage is; and beside urgency
 * the order's "Güncellendi" mark, saved on the tap the same way.
 *
 * <p><b>Always the same controls in the same places</b>, so setting one never moves anything else in
 * the drawer. They lock while a save or the read after it is out: every change of the terms travels with the order's
 * other values (`termsBody`), and a second change before the first has been read back would send the old
 * ones.</p>
 *
 * <p><b>The mark is not a term</b>: it goes by its own call and sends nothing of the terms. Set by hand on either
 * channel — so a payment or a parcel changed in the drawer can be marked without opening the form — and on a web order
 * it is what keeps ikas from writing the order back; a marked web order says, beside the switch, what ikas still
 * writes. The two switches sit together, so on a phone they wrap as one row under the date.</p>
 *
 * <p><b>Applied first, put back on failure</b>: the control shows the change at once; if the server refuses,
 * the interceptor says why and the control returns to what the order holds.</p>
 *
 * <p><b>A web order's mark comes off only after a yes</b>: unmarked, the order follows ikas again, and ikas's next
 * change of it rewrites what the tenant set right — so the tap asks first, with that fact. Declined, the switch is on
 * again and nothing is sent. Marking asks nothing, and neither does a WhatsApp order, which ikas never writes.</p>
 */
@Component({
  selector: 'app-order-terms-panel',
  imports: [DatePicker, DatePresets, Explain, FormsModule, ToggleSwitch],
  template: `
    <div
      class="flex flex-wrap items-end gap-x-6 gap-y-3"
      role="group"
      [attr.aria-label]="t('orderTracking.terms.group')"
    >
      <div class="flex flex-col gap-1">
        <label for="ot-terms-ship-after" class="text-muted-color text-sm">
          {{ t('orderTracking.field.specialShipDate')
          }}<app-explain key="orderTracking.help.shipAfter" />
        </label>
        <p-datepicker
          #shipAfter
          inputId="ot-terms-ship-after"
          [ngModel]="shown().shipAfter"
          (ngModelChange)="setShipAfter($event)"
          [minDate]="today"
          [showIcon]="true"
          [showClear]="true"
          [showButtonBar]="true"
          [disabled]="locked()"
          fluid
          class="w-44"
        >
          <ng-template #buttonbar>
            <app-date-presets [picker]="shipAfter" [days]="[0, 1, 3, 7]" />
          </ng-template>
        </p-datepicker>
      </div>
      <div class="flex flex-wrap items-center gap-x-6 gap-y-3 pb-1.5">
        <div class="flex items-center gap-2">
          <p-toggleswitch
            [ngModel]="shown().urgent"
            (ngModelChange)="setUrgent($event)"
            inputId="ot-terms-urgent"
            [disabled]="locked()"
          />
          <label for="ot-terms-urgent">{{ t('orderTracking.field.urgent') }}</label>
        </div>
        <div class="flex items-center gap-2">
          <p-toggleswitch
            [ngModel]="shown().marked"
            (ngModelChange)="setMarked($event)"
            inputId="ot-terms-marked"
            [disabled]="locked()"
          />
          <label for="ot-terms-marked">{{ t('orderTracking.field.markUpdated') }}</label>
          @if (web() && order().markedUpdatedAt) {
            <app-explain key="orderTracking.web.markedExplain" />
          }
        </div>
      </div>
    </div>
  `,
})
export class OrderTermsPanel {
  private readonly api = inject(OrderTrackingService);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();
  protected readonly today = startOfToday();

  readonly order = input.required<TrackedOrderListItemDto>();

  /** A web order: its mark is what keeps ikas from writing it back, and the switch says what ikas still writes. */
  readonly web = input(false);

  /** The order is being read again — the last change is still on its way back. */
  readonly busy = input(false);

  /** A change was saved: the drawer reads the order again and tells the list. */
  readonly saved = output<void>();

  protected readonly shown = linkedSignal<TrackedOrderListItemDto, Shown>({
    source: this.order,
    computation: (order) => ({
      shipAfter: order.specialShipDate ? parseDay(order.specialShipDate) : null,
      urgent: order.isUrgent,
      marked: order.markedUpdatedAt !== null,
    }),
  });

  /**
   * A change to the order's terms is on its way — from these controls or the notes beside them. Both send
   * all four values (`termsBody`), so neither sends again until the other's has landed and been read back.
   */
  readonly saving = model(false);

  /** A cancelled order is closed to change; every other waits for the last save to be read back. */
  protected readonly locked = computed(
    () => this.order().status === 'Cancelled' || this.saving() || this.busy(),
  );

  protected setShipAfter(date: Date | null): void {
    const order = this.order();
    void this.save({ shipAfter: date }, () =>
      this.api.updateTrackedOrderTerms(
        order.id,
        termsBody(order, { specialShipDate: formatDay(date) ?? null }),
      ),
    );
  }

  protected setUrgent(urgent: boolean): void {
    const order = this.order();
    void this.save({ urgent }, () =>
      this.api.updateTrackedOrderTerms(order.id, termsBody(order, { isUrgent: urgent })),
    );
  }

  protected setMarked(marked: boolean): void {
    const order = this.order();
    const id = order.id;
    const send = () => this.api.markTrackedOrderUpdated(id, { id, marked });
    if (marked || !this.web() || order.markedUpdatedAt === null) {
      void this.save({ marked }, send);
      return;
    }

    // The dialog sends it and keeps itself open on a refusal; however it is closed without a save, the switch goes
    // back on.
    const before = this.shown();
    this.shown.set({ ...before, marked });
    this.confirm.confirmAction(send, {
      header: this.t('orderTracking.field.markUpdated'),
      message: this.t('orderTracking.web.unmarkRewrites'),
      successMessage: this.t('orderTracking.event.OrderUnmarkedUpdated'),
      onSuccess: () => this.saved.emit(),
      onDismiss: () => this.shown.set(before),
    });
  }

  private async save(shown: Partial<Shown>, send: () => Observable<unknown>): Promise<void> {
    const before = this.shown();
    this.shown.set({ ...before, ...shown });
    const sent = await runBusy(
      this.saving,
      () => lastValueFrom(send()),
      () => this.saved.emit(),
    );
    // The interceptor said what went wrong; the control goes back to what the order holds.
    if (!sent) this.shown.set(before);
  }
}
