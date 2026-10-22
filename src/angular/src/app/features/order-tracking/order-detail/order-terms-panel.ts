import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { OrderKind, TrackedOrderListItemDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { runBusy } from '@core/ui';
import { Explain } from '@shared/ui';
import { formatDay, parseDay } from '@shared/utils/date-range';
import { labelledOptions } from '@shared/utils/labelled-options';
import { startOfToday } from 'date-fns';
import { DatePicker } from 'primeng/datepicker';
import { SelectButton } from 'primeng/selectbutton';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { lastValueFrom } from 'rxjs';
import { DatePresets } from '../date-presets';
import { ORDER_KINDS } from '../order-labels';
import { termsBody, type OrderTermsChange } from './order-terms-body';

/** What the three controls show: the order's kind, its ship-after day and whether it is urgent. */
interface Shown {
  kind: OrderKind;
  shipAfter: Date | null;
  urgent: boolean;
}

/**
 * How an order is to be handled — a new sale or a resend after a return, the day it may not ship before,
 * urgency — each changed where it is read and saved as it is changed, the way a piece's stage is.
 *
 * <p><b>Always the same three controls in the same places</b>, so setting one never moves anything else in
 * the drawer. They lock while a save or the read after it is out: every change travels with the order's
 * other values (`termsBody`), and a second change before the first has been read back would send the old
 * ones.</p>
 *
 * <p><b>Applied first, put back on failure</b>: the control shows the change at once; if the server refuses,
 * the interceptor says why and the control returns to what the order holds.</p>
 */
@Component({
  selector: 'app-order-terms-panel',
  imports: [DatePicker, DatePresets, Explain, FormsModule, SelectButton, ToggleSwitch],
  template: `
    <div
      class="flex flex-wrap items-end gap-x-6 gap-y-3"
      role="group"
      [attr.aria-label]="t('orderTracking.terms.group')"
    >
      <div class="flex flex-col gap-1">
        <span id="ot-terms-kind-label" class="text-muted-color text-sm">
          {{ t('orderTracking.field.kind') }}<app-explain key="orderTracking.help.kind" />
        </span>
        <p-selectbutton
          [ngModel]="shown().kind"
          (ngModelChange)="setKind($event)"
          [options]="kindOptions()"
          optionLabel="label"
          optionValue="value"
          [allowEmpty]="false"
          [disabled]="locked()"
          ariaLabelledBy="ot-terms-kind-label"
        />
      </div>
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
      <div class="flex items-center gap-2 pb-1.5">
        <p-toggleswitch
          [ngModel]="shown().urgent"
          (ngModelChange)="setUrgent($event)"
          inputId="ot-terms-urgent"
          [disabled]="locked()"
        />
        <label for="ot-terms-urgent">{{ t('orderTracking.field.urgent') }}</label>
      </div>
    </div>
  `,
})
export class OrderTermsPanel {
  private readonly api = inject(OrderTrackingService);
  protected readonly t = injectT();
  protected readonly today = startOfToday();

  readonly order = input.required<TrackedOrderListItemDto>();

  /** The order is being read again — the last change is still on its way back. */
  readonly busy = input(false);

  /** A change was saved: the drawer reads the order again and tells the list. */
  readonly saved = output<void>();

  protected readonly kindOptions = computed(() =>
    labelledOptions(this.t, ORDER_KINDS, 'orderTracking.kind'),
  );

  protected readonly shown = linkedSignal<TrackedOrderListItemDto, Shown>({
    source: this.order,
    computation: (order) => ({
      kind: order.kind,
      shipAfter: order.specialShipDate ? parseDay(order.specialShipDate) : null,
      urgent: order.isUrgent,
    }),
  });

  /**
   * A change to the order's terms is on its way — from these controls or the notes beside them. Both send
   * all five values (`termsBody`), so neither sends again until the other's has landed and been read back.
   */
  readonly saving = model(false);

  /** A cancelled order is closed to change; every other waits for the last save to be read back. */
  protected readonly locked = computed(
    () => this.order().status === 'Cancelled' || this.saving() || this.busy(),
  );

  protected setKind(kind: OrderKind): void {
    void this.save({ kind }, { kind });
  }

  protected setShipAfter(date: Date | null): void {
    void this.save({ shipAfter: date }, { specialShipDate: formatDay(date) ?? null });
  }

  protected setUrgent(urgent: boolean): void {
    void this.save({ urgent }, { isUrgent: urgent });
  }

  private async save(shown: Partial<Shown>, change: OrderTermsChange): Promise<void> {
    const before = this.shown();
    this.shown.set({ ...before, ...shown });
    const order = this.order();
    const sent = await runBusy(
      this.saving,
      () => lastValueFrom(this.api.updateTrackedOrderTerms(order.id, termsBody(order, change))),
      () => this.saved.emit(),
    );
    // The interceptor said what went wrong; the control goes back to what the order holds.
    if (!sent) this.shown.set(before);
  }
}
