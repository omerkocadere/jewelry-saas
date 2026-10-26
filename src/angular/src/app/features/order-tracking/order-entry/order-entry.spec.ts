import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import type { TrackedOrderDetailDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderEntry } from './order-entry';

/** The form's own members, which its template reaches and a spec has to as well. */
interface Internals {
  orderForm: FieldTree<{ markUpdated: boolean }>;
}

type Ask = (options: { header: string; message: string }) => Promise<boolean>;

const MARKED = '2026-10-20T10:00:00+03:00';

/** An order as the form reads it — a web one unless said, of one piece the catalogue never knew. */
const detail = (markedUpdatedAt: string | null, isManual = false): TrackedOrderDetailDto =>
  ({
    isManual,
    customerNote: null,
    customerOtherOrders: [],
    addressLine: 'Moda Cd. 5',
    shippingFee: 0,
    order: {
      id: 7,
      number: 1006,
      customerKey: '+905321234567|ayseyilmaz',
      customerName: 'Ayşe Yılmaz',
      phone: '+905321234567',
      city: 'İstanbul',
      district: 'Kadıköy',
      orderedAt: '2026-10-20T10:00:00+03:00',
      specialShipDate: null,
      isUrgent: false,
      paymentMethod: 'CashOnDelivery',
      paymentStatus: null,
      paymentNote: null,
      giftNote: null,
      note: null,
      markedUpdatedAt,
      total: 1000,
      lines: [
        {
          id: 1,
          catalogProductId: null,
          productName: 'Harf Kolye',
          thumbnailUrl: null,
          quantity: 1,
          unitPrice: 1000,
          personalization: 'A',
          figure: null,
          chainType: null,
          size: null,
          plating: null,
          stoneStyle: null,
          designTemplate: null,
          fontByImage: false,
        },
      ],
    },
  }) as unknown as TrackedOrderDetailDto;

async function render(held: TrackedOrderDetailDto, answer = true) {
  const update = vi.fn<(id: number, body: unknown) => Observable<undefined>>(() => of(undefined));
  const ask = vi.fn<Ask>(() => Promise.resolve(answer));
  // What the form draws is not the question here: only what its save sends, and what it asks first.
  TestBed.overrideComponent(OrderEntry, { set: { imports: [], template: '' } });
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: ActivatedRoute,
        useValue: {
          snapshot: {
            paramMap: convertToParamMap({ id: '7' }),
            queryParamMap: convertToParamMap({}),
          },
        },
      },
      {
        provide: OrderTrackingService,
        useValue: {
          getTrackedOrder: () => of(held),
          getTurkeyPlaces: () => of([]),
          getOrderTrackingSetup: () => of(null),
          getCustomerHistory: () => of({ orderCount: 0, returnCount: 0 }),
          updateTrackedOrder: update,
        },
      },
      { provide: ConfirmDialogHelper, useValue: { ask } },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
      { provide: NavigationStore, useValue: {} },
    ],
  });
  const fixture = TestBed.createComponent(OrderEntry);
  fixture.detectChanges();
  await fixture.whenStable();
  const form = (fixture.componentInstance as unknown as Internals).orderForm;
  return { form, update, ask };
}

/** What the save sent as the order's mark; undefined when nothing was sent. */
const sentMark = (update: ReturnType<typeof vi.fn>) =>
  (update.mock.calls[0]?.[1] as { markUpdated: boolean } | undefined)?.markUpdated;

describe('OrderEntry — taking the mark off', () => {
  // Off on a marked web order hands it back to ikas, whose next change of it rewrites what the shop set right: asked
  // on the save, not on every turn of the switch.
  it('asks before a save takes a web order’s mark off, and saves on a yes', async () => {
    const { form, update, ask } = await render(detail(MARKED), true);

    form.markUpdated().value.set(false);
    expect(ask).not.toHaveBeenCalled();
    await submit(form);

    expect(ask).toHaveBeenCalledTimes(1);
    expect(ask.mock.calls[0][0].message).toBe('orderTracking.web.unmarkRewrites');
    expect(sentMark(update)).toBe(false);
  });

  it('sends nothing on a no, and the switch is on again', async () => {
    const { form, update, ask } = await render(detail(MARKED), false);

    form.markUpdated().value.set(false);
    await submit(form);

    expect(ask).toHaveBeenCalledTimes(1);
    expect(update).not.toHaveBeenCalled();
    expect(form.markUpdated().value()).toBe(true);
  });

  it('asks nothing when the mark stays, or on a WhatsApp order', async () => {
    const kept = await render(detail(MARKED));
    await submit(kept.form);
    expect(kept.ask).not.toHaveBeenCalled();
    expect(sentMark(kept.update)).toBe(true);

    TestBed.resetTestingModule();
    const typed = await render(detail(MARKED, true));
    typed.form.markUpdated().value.set(false);
    await submit(typed.form);
    expect(typed.ask).not.toHaveBeenCalled();
    expect(sentMark(typed.update)).toBe(false);
  });
});
