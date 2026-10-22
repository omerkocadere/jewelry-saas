import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import type { TrackedOrderDetailDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { describe, expect, it } from 'vitest';
import { OrderShipmentDialog } from './order-dialogs';

const detail = (): TrackedOrderDetailDto =>
  ({
    order: { id: 7, trackingNumber: null },
    carrier: null,
    shippedAt: null,
    deliveredAt: null,
  }) as unknown as TrackedOrderDetailDto;

/** The dialog's form, as its template binds it. */
interface ShipmentSeams {
  shipmentForm: FieldTree<{ carrier: string; trackingNumber: string }>;
}

describe('OrderShipmentDialog', () => {
  // The drawer reads the order again after any change behind the dialog — a stage, urgency. The tracking
  // number half typed in the open dialog must stay; only opening the dialog starts it over.
  it('keeps a tracking number being typed when the order is read again', async () => {
    TestBed.configureTestingModule({
      imports: [OrderShipmentDialog],
      providers: [
        provideTranslocoTesting(),
        { provide: OrderTrackingService, useValue: {} },
        { provide: ToastHelper, useValue: {} },
      ],
    }).overrideComponent(OrderShipmentDialog, { set: { template: '', imports: [] } });

    const fixture = TestBed.createComponent(OrderShipmentDialog);
    const held = detail();
    fixture.componentRef.setInput('visible', true);
    fixture.componentRef.setInput('order', held);
    fixture.detectChanges();
    const form = (fixture.componentInstance as unknown as ShipmentSeams).shipmentForm;

    form.trackingNumber().value.set('8159620746');
    fixture.componentRef.setInput('order', { ...held, order: { ...held.order } });
    fixture.detectChanges();

    expect(form.trackingNumber().value()).toBe('8159620746');
  });
});
