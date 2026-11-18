import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type {
  DhlParcelListItemDto,
  DhlSuggestedOrderDto,
  DhlSuggestionDto,
  GetTrackedOrdersParams,
  PaginatedListOfTrackedOrderListItemDto,
  TieDhlParcelRequest,
  TrackedOrderDetailDto,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { NavigationStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { firstValueFrom, of, Subject, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { DhlMatchSheet } from './dhl-match-sheet';

/** What the template binds: the picks, the line under them, the offer of DHL's figure, and the tie. */
interface SheetSeams {
  toggleSuggestion(suggestion: DhlSuggestionDto): void;
  pickedIds(): number[];
  sumLine(): string;
  offersTake(): boolean;
  tieLine(): string;
  mixedCustomers(): string | null;
  take: { set(on: boolean): void };
  tie(): Promise<void>;
  toggleFound(order: TrackedOrderListItemDto): Promise<void>;
  search: { set(text: string): void };
}

const order = (over: Partial<DhlSuggestedOrderDto>): DhlSuggestedOrderDto => ({
  id: 1,
  number: 2841,
  customerName: 'Aslı Yılmaz',
  city: 'İzmir',
  orderedOn: '2026-10-20',
  channel: 'WhatsApp',
  paymentMethod: 'CashOnDelivery',
  expectedDoorAmount: 1500,
  total: 1500,
  shippedByHand: false,
  ...over,
});

const offer = (orders: DhlSuggestedOrderDto[]): DhlSuggestionDto => ({
  orders,
  name: 'Same',
  cityAgrees: true,
  amountAgrees: false,
  rivals: 0,
  ordersAmount: orders.reduce((sum, o) => sum + (o.expectedDoorAmount ?? o.total), 0),
});

const first = order({ id: 1, number: 2841 });
const second = order({ id: 2, number: 2856 });
/** Paid by bank transfer, nothing left to collect — DHL collected 1.500 at the door all the same. */
const transfer = order({
  id: 3,
  number: 2790,
  paymentMethod: 'BankTransfer',
  expectedDoorAmount: 0,
  total: 1500,
});

const parcel = (doorAmount: number): DhlParcelListItemDto => ({
  id: 9,
  trackingNumber: '123456788619',
  shippedOn: '2026-10-26',
  recipientName: 'MEHMET KAYA',
  city: 'AFYON',
  doorAmount,
  step: 'ComingBack',
  statusText: 'Geri Geliyor',
  orders: [],
  waitReason: 'NoOrder',
  waitOrderNumber: null,
  best: null,
  doorGap: null,
});

/** A WhatsApp bank-transfer order the search found: its remainder is read before it is ticked. */
const found = {
  id: 40,
  number: 7,
  channel: 'WhatsApp',
  status: 'Open',
  customerName: 'Mehmet Kaya',
  city: 'Afyonkarahisar',
  orderedAt: '2026-10-21T09:00:00Z',
  paymentMethod: 'BankTransfer',
  total: 1500,
  dhlParcelId: null,
} as unknown as TrackedOrderListItemDto;

async function render(
  doorAmount: number,
  {
    getTrackedOrder = vi.fn<(id: number) => Observable<TrackedOrderDetailDto>>(() =>
      of({ remainingCollection: 0 } as TrackedOrderDetailDto),
    ),
  } = {},
) {
  const getTrackedOrders = vi.fn<
    (params: GetTrackedOrdersParams) => Observable<PaginatedListOfTrackedOrderListItemDto>
  >(() => of({ items: [] } as unknown as PaginatedListOfTrackedOrderListItemDto));
  const tieDhlParcel = vi.fn<(id: number, body: TieDhlParcelRequest) => Observable<undefined>>(() =>
    of(undefined),
  );
  TestBed.configureTestingModule({
    imports: [DhlMatchSheet],
    providers: [
      provideRouter([]),
      provideTranslocoTesting({
        'orderTracking.dhl.sheet.sumEqual': '{{sum}} = DHL {{dhl}}',
        'orderTracking.dhl.sheet.sumDiffers': '{{sum}} ≠ DHL {{dhl}}',
        'orderTracking.dhl.sheet.tieLine': 'Tied to {{recipient}} · {{tracking}}',
        'orderTracking.dhl.sheet.mixedCustomers': 'Different customers: {{names}}',
      }),
      {
        provide: OrderTrackingService,
        useValue: {
          getDhlParcelSuggestions: () => of([offer([first]), offer([transfer])]),
          getTrackedOrders,
          getTrackedOrder,
          tieDhlParcel,
        },
      },
      { provide: NavigationStore, useValue: { isMobile: signal(true) } },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
    ],
  }).overrideComponent(DhlMatchSheet, { set: { template: '', imports: [] } });

  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  const fixture = TestBed.createComponent(DhlMatchSheet);
  fixture.componentRef.setInput('parcel', parcel(doorAmount));
  fixture.componentRef.setInput('visible', true);
  const tied = vi.fn();
  fixture.componentInstance.tied.subscribe(tied);
  fixture.detectChanges();
  await fixture.whenStable();
  return {
    sheet: fixture.componentInstance as unknown as SheetSeams,
    fixture,
    tieDhlParcel,
    tied,
    getTrackedOrders,
  };
}

describe('DhlMatchSheet', () => {
  it('selecting two orders shows their sum against DHL’s', async () => {
    const { sheet } = await render(3000);

    sheet.toggleSuggestion(offer([first]));
    expect(sheet.sumLine()).toBe('₺1,500 ≠ DHL ₺3,000');

    sheet.toggleSuggestion(offer([second]));
    expect(sheet.pickedIds()).toEqual([1, 2]);
    expect(sheet.sumLine()).toBe('₺3,000 = DHL ₺3,000');
  });

  it('says which parcel the ticked orders are tied to', async () => {
    const { sheet } = await render(3000);

    expect(sheet.tieLine()).toBe('Tied to MEHMET KAYA · 123456788619');
  });

  it('asks about ticked orders of different customers, naming them', async () => {
    const { sheet } = await render(3000);
    const other = order({ id: 5, number: 2900, customerName: 'Büşra Başaran' });

    sheet.toggleSuggestion(offer([first]));
    expect(sheet.mixedCustomers()).toBeNull();

    sheet.toggleSuggestion(offer([other]));
    expect(sheet.mixedCustomers()).toBe('Different customers: Aslı Yılmaz, Büşra Başaran');

    sheet.toggleSuggestion(offer([other]));
    expect(sheet.mixedCustomers()).toBeNull();
  });

  it('does not ask about one customer’s orders, however the name is spelled', async () => {
    const { sheet } = await render(3000);

    sheet.toggleSuggestion(offer([first]));
    // The same words in another order, in capitals and without the Turkish letters.
    sheet.toggleSuggestion(offer([order({ id: 6, number: 2860, customerName: 'YILMAZ ASLI' })]));
    sheet.toggleSuggestion(offer([order({ id: 7, number: 2870, customerName: 'asli yilmaz' })]));

    expect(sheet.pickedIds()).toEqual([1, 6, 7]);
    expect(sheet.mixedCustomers()).toBeNull();
  });

  it('picks a pair offered together in one tap, and lets go of it in one', async () => {
    const { sheet } = await render(3000);

    sheet.toggleSuggestion(offer([first, second]));
    expect(sheet.pickedIds()).toEqual([1, 2]);

    sheet.toggleSuggestion(offer([first, second]));
    expect(sheet.pickedIds()).toEqual([]);
  });

  it('offers DHL’s amount only for one bank-transfer order', async () => {
    const { sheet } = await render(1500);

    sheet.toggleSuggestion(offer([transfer]));
    expect(sheet.offersTake()).toBe(true);

    // Two orders: DHL's one figure belongs to neither.
    sheet.toggleSuggestion(offer([first]));
    expect(sheet.offersTake()).toBe(false);

    // A cash order has no remainder to take it.
    sheet.toggleSuggestion(offer([transfer]));
    expect(sheet.pickedIds()).toEqual([1]);
    expect(sheet.offersTake()).toBe(false);
  });

  it('does not offer DHL’s amount when it already agrees, or is above the order’s total', async () => {
    const agrees = await render(0);
    agrees.sheet.toggleSuggestion(offer([transfer]));
    expect(agrees.sheet.offersTake()).toBe(false);

    TestBed.resetTestingModule();
    const above = await render(2000);
    above.sheet.toggleSuggestion(offer([transfer]));
    expect(above.sheet.offersTake()).toBe(false);
  });

  it('Eşleştir sends the chosen order ids', async () => {
    const { sheet, fixture, tieDhlParcel, tied } = await render(3000);

    sheet.toggleSuggestion(offer([first]));
    sheet.toggleSuggestion(offer([second]));
    await sheet.tie();

    expect(tieDhlParcel).toHaveBeenCalledWith(9, { orderIds: [1, 2], takeDhlAmount: false });
    expect(tied).toHaveBeenCalledTimes(1);
    expect(fixture.componentInstance.visible()).toBe(false);
  });

  it('sends DHL’s amount only when it was offered and ticked', async () => {
    const { sheet, tieDhlParcel } = await render(1500);

    sheet.toggleSuggestion(offer([transfer]));
    sheet.take.set(true);
    await sheet.tie();

    expect(tieDhlParcel).toHaveBeenCalledWith(9, { orderIds: [3], takeDhlAmount: true });
  });

  it('forgets a ticked offer when the selection changes', async () => {
    const { sheet, tieDhlParcel } = await render(1500);

    sheet.toggleSuggestion(offer([transfer]));
    sheet.take.set(true);
    sheet.toggleSuggestion(offer([transfer]));
    sheet.toggleSuggestion(offer([transfer]));
    await sheet.tie();

    expect(tieDhlParcel).toHaveBeenCalledWith(9, { orderIds: [3], takeDhlAmount: false });
  });

  // A tenant's first orders have one digit: "7" is an order number, and is asked. One letter is not.
  it('searches one digit, but not one letter', async () => {
    const { sheet, fixture, getTrackedOrders } = await render(1500);

    sheet.search.set('a');
    await new Promise((resolve) => setTimeout(resolve, 400));
    fixture.detectChanges();
    expect(getTrackedOrders).not.toHaveBeenCalled();

    sheet.search.set('7');
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(getTrackedOrders).toHaveBeenCalledWith(
        { SearchTerm: '7', PageSize: 10 },
        expect.anything(),
      );
    });
  });

  // The remainder's read is slow; the sheet may have moved to another parcel by the time it answers.
  it('never ticks a slow read’s order into another parcel’s selection', async () => {
    const reply = new Subject<TrackedOrderDetailDto>();
    const { sheet, fixture } = await render(1500, { getTrackedOrder: vi.fn(() => reply) });

    const ticking = sheet.toggleFound(found);
    fixture.componentRef.setInput('parcel', { ...parcel(1500), id: 10 });
    fixture.detectChanges();
    reply.next({ remainingCollection: 0 } as TrackedOrderDetailDto);
    reply.complete();
    await ticking;

    expect(sheet.pickedIds()).toEqual([]);
  });

  it('ticks a found bank-transfer order with its remainder once read', async () => {
    const { sheet } = await render(1500);

    await sheet.toggleFound(found);

    expect(sheet.pickedIds()).toEqual([40]);
    expect(sheet.offersTake()).toBe(true);
  });
});
