import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import type { TrackedOrderDetailDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { formatDay } from '@shared/utils/date-range';
import { describe, expect, it } from 'vitest';
import { OrderShipmentDialog } from './order-dialogs';

const detail = (): TrackedOrderDetailDto =>
  ({
    // 00:30 tenant time on the 29th — still the 28th in UTC.
    order: { id: 7, trackingNumber: null, orderedAt: '2026-10-28T21:30:00Z' },
    carrier: null,
    shippedAt: null,
    deliveredAt: null,
    returnedAt: null,
  }) as unknown as TrackedOrderDetailDto;

/** The dialog's form, as its template binds it. */
interface ShipmentSeams {
  shipmentForm: FieldTree<{
    carrier: string;
    trackingNumber: string;
    deliveredOn: Date | null;
    returnedOn: Date | null;
  }>;
}

function open(order: TrackedOrderDetailDto) {
  TestBed.configureTestingModule({
    imports: [OrderShipmentDialog],
    providers: [
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: {} },
      { provide: ToastHelper, useValue: {} },
    ],
  }).overrideComponent(OrderShipmentDialog, { set: { template: '', imports: [] } });
  const fixture = TestBed.createComponent(OrderShipmentDialog);
  fixture.componentRef.setInput('visible', true);
  fixture.componentRef.setInput('order', order);
  fixture.detectChanges();
  return { fixture, form: (fixture.componentInstance as unknown as ShipmentSeams).shipmentForm };
}

describe('OrderShipmentDialog', () => {
  // A parcel is delivered or it comes back: one day typed locks the other.
  it('locks the delivered day while a returned day is set, and the other way round', () => {
    const { form } = open(detail());

    form.returnedOn().value.set(new Date(2026, 9, 22));
    expect(form.deliveredOn().disabled()).toBe(true);

    form.returnedOn().value.set(null);
    form.deliveredOn().value.set(new Date(2026, 9, 22));
    expect(form.returnedOn().disabled()).toBe(true);
  });

  // #1490: a return typed eight days before its order. Nothing happens to a parcel before the tenant's order day; a
  // delivery or a return comes no earlier than the day it left, or — none written — that order day.
  it('offers no day before the order, and none before the parcel left', () => {
    const { fixture, form } = open(detail());
    const seams = fixture.componentInstance as unknown as {
      orderDay(): Date;
      arrivesFrom(): Date;
      shipmentForm: FieldTree<{ shippedOn: Date | null }>;
    };

    expect(formatDay(seams.orderDay())).toBe('2026-10-29');
    expect(formatDay(seams.arrivesFrom())).toBe('2026-10-29');
    seams.shipmentForm.shippedOn().value.set(new Date(2026, 9, 30));
    expect(formatDay(seams.arrivesFrom())).toBe('2026-10-30');
    expect(form.returnedOn().disabled()).toBe(false);
  });

  it('starts from the day the parcel came back', () => {
    const { form } = open({
      ...detail(),
      returnedAt: '2026-10-22T00:00:00+03:00',
    } as TrackedOrderDetailDto);

    expect(formatDay(form.returnedOn().value())).toBe('2026-10-22');
  });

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

  // A web order not yet marked: a save that changes the parcel marks it, so the dialog says so before — and only once
  // something differs from what the order holds, as the server compares it.
  it('warns of the mark on an unmarked web order once the parcel differs', () => {
    const web = {
      ...detail(),
      isManual: false,
      carrier: null,
      order: { id: 7, trackingNumber: null, markedUpdatedAt: null },
    } as unknown as TrackedOrderDetailDto;
    const { fixture, form } = open(web);
    const seams = fixture.componentInstance as unknown as { warnsOfMark(): boolean };

    // A web order with no carrier opens with none: nothing differs yet, so nothing is said.
    expect(form.carrier().value()).toBe('');
    expect(seams.warnsOfMark()).toBe(false);
    form.trackingNumber().value.set('  ');
    expect(seams.warnsOfMark()).toBe(false);
    form.trackingNumber().value.set('8159620746');
    expect(seams.warnsOfMark()).toBe(true);
  });

  // The tenant ships its own orders by DHL: a typed order with no carrier opens with it, ready to save.
  it('fills the carrier in only on a WhatsApp order', () => {
    const { form } = open({ ...detail(), isManual: true } as unknown as TrackedOrderDetailDto);

    expect(form.carrier().value()).toBe('DHL eCommerce');
  });

  it('says nothing of the mark on a WhatsApp order, nor on a web order already marked', () => {
    const typed = { ...detail(), isManual: true } as unknown as TrackedOrderDetailDto;
    const marked = {
      ...detail(),
      isManual: false,
      order: { id: 7, trackingNumber: null, markedUpdatedAt: '2026-10-20T10:00:00+03:00' },
    } as unknown as TrackedOrderDetailDto;

    for (const order of [typed, marked]) {
      TestBed.resetTestingModule();
      const { fixture, form } = open(order);
      form.trackingNumber().value.set('8159620746');
      expect(
        (fixture.componentInstance as unknown as { warnsOfMark(): boolean }).warnsOfMark(),
      ).toBe(false);
    }
  });
});
