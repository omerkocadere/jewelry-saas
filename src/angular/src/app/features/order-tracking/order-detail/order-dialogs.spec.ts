import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import type { TrackedOrderDetailDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { formatDay, tenantDayOf } from '@shared/utils/date-range';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderShipmentDialog } from './order-dialogs';

const detail = (): TrackedOrderDetailDto =>
  ({
    // 00:30 tenant time on the 29th — still the 28th in UTC.
    order: { id: 7, trackingNumber: null, orderedAt: '2026-10-28T21:30:00Z', shippedAt: null },
    carrier: null,
    deliveredAt: null,
    returnedAt: null,
  }) as unknown as TrackedOrderDetailDto;

/** The dialog's form, as its template binds it. */
interface ShipmentSeams {
  shipmentForm: FieldTree<{
    carrier: string;
    trackingNumber: string;
    shippedOn: Date | null;
    deliveredOn: Date | null;
    returnedOn: Date | null;
  }>;
}

function open(
  order: TrackedOrderDetailDto,
  seams: { api?: object; confirm?: object; words?: Record<string, string> } = {},
) {
  TestBed.configureTestingModule({
    imports: [OrderShipmentDialog],
    providers: [
      provideTranslocoTesting(seams.words),
      { provide: OrderTrackingService, useValue: seams.api ?? {} },
      { provide: ToastHelper, useValue: {} },
      { provide: ConfirmDialogHelper, useValue: seams.confirm ?? {} },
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

  // #1490: a return typed eight days before its order. A delivery or a return comes no earlier than the day the parcel
  // left, or — none written — the tenant's order day. The day it leaves is free: before the order was typed, or tomorrow.
  it('offers no delivery or return before the parcel left', () => {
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
        { provide: ConfirmDialogHelper, useValue: {} },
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
  // A web order opens on DHL too while its parcel is still to hand over; the carrier ikas gave it stays, and an order
  // delivered or returned with no parcel behind it (ikas's word) opens as it is.
  it('opens an order holding no carrier on DHL, and keeps the carrier one holds', () => {
    const carrierOf = (order: TrackedOrderDetailDto) => {
      TestBed.resetTestingModule();
      return open(order).form.carrier().value();
    };
    const web = (status: string, carrier: string | null = null) =>
      ({
        ...detail(),
        isManual: false,
        carrier,
        order: { ...detail().order, status },
      }) as unknown as TrackedOrderDetailDto;

    expect(carrierOf({ ...detail(), isManual: true } as unknown as TrackedOrderDetailDto)).toBe(
      'DHL eCommerce',
    );
    expect(carrierOf(web('Open'))).toBe('DHL eCommerce');
    expect(carrierOf(web('Shipped'))).toBe('DHL eCommerce');
    expect(carrierOf(web('Open', 'Aras Kargo'))).toBe('Aras Kargo');
    expect(carrierOf(web('Delivered'))).toBe('');
    expect(carrierOf(web('Returned'))).toBe('');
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

  // The day "Kargo bilgisi" is opened on is the day the parcel goes, unless the tenant says otherwise — and the tenant's
  // own day, not the reader's clock's.
  it('opens a parcel with no day on today, and any other as it is', () => {
    const today = tenantDayOf(new Date().toISOString());
    const parcel = (
      status: string,
      days: { shippedAt?: string; deliveredAt?: string } = {},
    ): TrackedOrderDetailDto =>
      ({
        ...detail(),
        deliveredAt: days.deliveredAt ?? null,
        order: { ...detail().order, status, shippedAt: days.shippedAt ?? null },
      }) as unknown as TrackedOrderDetailDto;
    const opensOn = (order: TrackedOrderDetailDto) => {
      TestBed.resetTestingModule();
      return formatDay(open(order).form.shippedOn().value()) ?? null;
    };

    expect(opensOn(parcel('Open'))).toBe(today);
    expect(opensOn(parcel('Shipped'))).toBe(today);
    // Delivered or returned with no day behind it (ikas's word) is no parcel to hand over.
    expect(opensOn(parcel('Delivered'))).toBeNull();
    expect(opensOn(parcel('Returned'))).toBeNull();
    // A parcel that has a day opens on it, whichever day it was — even one before the order was typed (the 29th).
    expect(opensOn(parcel('Shipped', { shippedAt: '2026-10-20T00:00:00+03:00' }))).toBe(
      '2026-10-20',
    );
    // A delivery written with no shipped day is not given one: it would be after the delivery.
    expect(opensOn(parcel('Delivered', { deliveredAt: '2026-10-22T00:00:00+03:00' }))).toBeNull();
  });

  // #1206: the day was cleared and saved, and the next opening put today back; the parcel was removed, and the next
  // opening showed DHL and today as if it were still there. The boxes suggest only for an order holding no parcel; one
  // that holds any — a carrier alone too — opens as saved, and a day cleared stays cleared.
  it('opens a parcel the order holds as saved, never with the day put back', () => {
    const opensOn = (order: object) => {
      TestBed.resetTestingModule();
      return formatDay(open(order as TrackedOrderDetailDto).form.shippedOn().value()) ?? null;
    };
    const held = { ...detail(), isManual: true, order: { ...detail().order, status: 'Open' } };

    expect(opensOn(held)).toBe(tenantDayOf(new Date().toISOString()));
    expect(opensOn({ ...held, carrier: 'DHL eCommerce' })).toBeNull();
    expect(opensOn({ ...held, order: { ...held.order, trackingNumber: '123', status: 'Shipped' } })).toBeNull();
  });

  // The boxes' DHL and today are a suggestion while the order holds no parcel, and the dialog says so; with a parcel held,
  // what shows is what is saved, and an order delivered or returned with no parcel (ikas's word) suggests nothing.
  it('says the boxes are a suggestion only while the order holds no parcel', () => {
    const suggests = (order: object) => {
      TestBed.resetTestingModule();
      const { fixture } = open(order as TrackedOrderDetailDto);
      return (fixture.componentInstance as unknown as { suggests(): boolean }).suggests();
    };
    const typed = { ...detail(), isManual: true };
    const web = (status: string) => ({
      ...detail(),
      isManual: false,
      order: { ...detail().order, status },
    });

    expect(suggests(typed)).toBe(true);
    expect(suggests(web('Open'))).toBe(true);
    expect(suggests({ ...typed, carrier: 'DHL eCommerce' })).toBe(false);
    expect(suggests({ ...typed, order: { ...typed.order, shippedAt: '2026-10-30T00:00:00+03:00' } })).toBe(false);
    expect(suggests(web('Delivered'))).toBe(false);
  });

  // #1206: DHL saved with the day cleared left an order holding a carrier and no parcel. A carrier or a tracking number
  // with no day at all is refused on the ship day; another day of the parcel is enough, and so are empty boxes (the way
  // out of a parcel is "Kargo bilgisini kaldır").
  it('asks for the ship day when a carrier or a tracking number has no day at all', () => {
    const typed = {
      ...detail(),
      isManual: true,
      order: { ...detail().order, status: 'Open' },
    } as unknown as TrackedOrderDetailDto;
    const { fixture, form } = open(typed);
    const needs = () =>
      (fixture.componentInstance as unknown as { needsShipDay(): boolean }).needsShipDay();

    // It opens on DHL and today: nothing is missing.
    expect(needs()).toBe(false);

    form.shippedOn().value.set(null);
    expect(needs()).toBe(true);
    form.shippedOn().markAsTouched();
    expect(form.shippedOn().errors().map((error) => error.kind)).toEqual(['shipDayRequired']);

    form.deliveredOn().value.set(new Date(2026, 9, 30));
    expect(needs()).toBe(false);

    form.deliveredOn().value.set(null);
    form.carrier().value.set('  ');
    expect(needs()).toBe(false);
    form.trackingNumber().value.set('8159620746');
    expect(needs()).toBe(true);
  });

  // A parcel ikas says has left, with no ship day on record, asks for none: the day is ikas's to give. Not so while ikas
  // still has the order open, nor once a day is on record and cleared.
  it('asks no ship day of a parcel ikas says has left and holds no day for', () => {
    const web = (channelStatus: string, shippedAt: string | null = null) =>
      ({
        ...detail(),
        isManual: false,
        carrier: 'DHL eCommerce',
        order: { ...detail().order, status: 'Open', channelStatus, shippedAt },
      }) as unknown as TrackedOrderDetailDto;
    const needs = (order: TrackedOrderDetailDto, clearDay = false) => {
      TestBed.resetTestingModule();
      const { fixture, form } = open(order);
      if (clearDay) form.shippedOn().value.set(null);
      return (fixture.componentInstance as unknown as { needsShipDay(): boolean }).needsShipDay();
    };

    for (const channelStatus of ['Shipped', 'Delivered', 'Returned'])
      expect(needs(web(channelStatus))).toBe(false);
    expect(needs(web('Open'))).toBe(true);
    expect(needs(web('Delivered', '2026-10-20T00:00:00+03:00'))).toBe(false);
    expect(needs(web('Delivered', '2026-10-20T00:00:00+03:00'), true)).toBe(true);
  });

  // "Kargo bilgisini kaldır" is offered where there is a parcel to take out — and, on a web order, one that is not ikas's.
  it('offers to remove a parcel the order holds, never one ikas holds', () => {
    const canRemove = (order: object) => {
      TestBed.resetTestingModule();
      const { fixture } = open(order as TrackedOrderDetailDto);
      return (fixture.componentInstance as unknown as { canRemove(): boolean }).canRemove();
    };
    const typed = { ...detail(), isManual: true };

    expect(canRemove(typed)).toBe(false);
    expect(canRemove({ ...typed, order: { ...typed.order, trackingNumber: '123' } })).toBe(true);
    expect(canRemove({ ...typed, carrier: 'DHL' })).toBe(true);
    expect(canRemove({ ...typed, order: { ...typed.order, shippedAt: '2026-10-30T00:00:00+03:00' } })).toBe(true);

    const web = { ...detail(), isManual: false, order: { ...detail().order, trackingNumber: '123' } };
    expect(canRemove({ ...web, order: { ...web.order, channelStatus: 'Open' } })).toBe(true);
    expect(canRemove({ ...web, order: { ...web.order, channelStatus: 'Shipped' } })).toBe(false);
    expect(canRemove({ ...web, order: { ...web.order, channelStatus: 'Delivered' } })).toBe(false);
  });

  // The way out of a parcel typed by mistake: the same save with nothing in it, asked first, and the drawer behind reads
  // the order again.
  it('removes the parcel by saving it empty, after the tenant says yes', () => {
    const record = vi.fn(() => of(null));
    const confirmRemove = vi.fn();
    const { fixture } = open(
      {
        ...detail(),
        isManual: true,
        carrier: 'DHL',
        order: { ...detail().order, trackingNumber: '123' },
      } as unknown as TrackedOrderDetailDto,
      { api: { recordTrackedOrderShipment: record }, confirm: { confirmRemove } },
    );
    const seams = fixture.componentInstance as unknown as { removeParcel(): void };
    const saved = vi.fn();
    fixture.componentInstance.saved.subscribe(saved);

    seams.removeParcel();
    // Nothing is sent before the answer.
    expect(record).not.toHaveBeenCalled();
    expect(confirmRemove).toHaveBeenCalledTimes(1);

    const [operation, options] = confirmRemove.mock.calls[0] as [
      () => { subscribe(): void },
      { onSuccess(): void },
    ];
    operation().subscribe();
    expect(record).toHaveBeenCalledWith(7, {
      orderId: 7,
      carrier: null,
      trackingNumber: null,
      shippedOn: null,
      deliveredOn: null,
      returnedOn: null,
    });

    options.onSuccess();
    expect(saved).toHaveBeenCalledTimes(1);
    expect(fixture.componentInstance.visible()).toBe(false);
  });

  // The export wrote this parcel: what DHL says is not typed over, and the one way out is "Eşleşmeyi kaldır".
  describe('a DHL parcel', () => {
    const tied = (): TrackedOrderDetailDto =>
      ({
        ...detail(),
        isManual: false,
        carrier: 'DHL eCommerce',
        order: {
          ...detail().order,
          status: 'Shipped',
          trackingNumber: '8159620746',
          shippedAt: '2026-10-28T21:00:00Z',
          dhlParcelId: 9,
          carrierStatusAt: '2026-11-02T14:28:00Z',
        },
      }) as unknown as TrackedOrderDetailDto;

    it('opens with every field read-only, and a parcel not from DHL with none', () => {
      const { form } = open(tied());
      for (const field of [
        form.carrier,
        form.trackingNumber,
        form.shippedOn,
        form.deliveredOn,
        form.returnedOn,
      ])
        expect(field().disabled()).toBe(true);

      TestBed.resetTestingModule();
      const typed = open({ ...detail(), isManual: true } as unknown as TrackedOrderDetailDto).form;
      expect(typed.carrier().disabled()).toBe(false);
      expect(typed.trackingNumber().disabled()).toBe(false);
      expect(typed.shippedOn().disabled()).toBe(false);
    });

    // "DHL'den geldi · 3 Kas yüklemesi": the tenant's day the export's state was read — 01:30 on the 3rd in Istanbul is still
    // the 2nd in UTC. A parcel with no read moment says only where it came from.
    it('says the tenant’s day the state was read in the note, and only where it came from when there is none', () => {
      const words = {
        'orderTracking.dhl.lockedNote': 'From DHL · uploaded {{day}}',
        'orderTracking.dhl.fromDhl': 'From DHL',
      };
      const noteOf = (at: string | null) => {
        TestBed.resetTestingModule();
        const order = tied();
        const { fixture } = open(
          { ...order, order: { ...order.order, carrierStatusAt: at } } as TrackedOrderDetailDto,
          { words },
        );
        TestBed.inject(TranslocoService).load(DEFAULT_LANG).subscribe();
        return (fixture.componentInstance as unknown as { lockedNote(): string }).lockedNote();
      };

      expect(noteOf('2026-11-02T22:30:00Z')).toBe('From DHL · uploaded 3 Nov');
      expect(noteOf(null)).toBe('From DHL');
    });

    it('takes the match off after the tenant says yes, by the parcel’s id and not the order’s', () => {
      const untie = vi.fn(() => of(undefined));
      const confirmRemove = vi.fn();
      const { fixture } = open(tied(), {
        api: { untieDhlParcel: untie },
        confirm: { confirmRemove },
      });
      const seams = fixture.componentInstance as unknown as { untieParcel(): void };
      const saved = vi.fn();
      fixture.componentInstance.saved.subscribe(saved);

      seams.untieParcel();
      expect(untie).not.toHaveBeenCalled();
      expect(confirmRemove).toHaveBeenCalledTimes(1);

      const [operation, options] = confirmRemove.mock.calls[0] as [
        () => { subscribe(): void },
        { onSuccess(): void },
      ];
      operation().subscribe();
      expect(untie).toHaveBeenCalledWith(9);

      options.onSuccess();
      expect(saved).toHaveBeenCalledTimes(1);
      expect(fixture.componentInstance.visible()).toBe(false);
    });
  });
});
