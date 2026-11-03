import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type {
  DhlParcelListItemDto,
  DhlSuggestedOrderDto,
  DhlSuggestionDto,
  TieDhlParcelRequest,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { NavigationStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { firstValueFrom, of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { DhlMatchSheet } from './dhl-match-sheet';

/** What the template binds: the picks, the line under them, the offer of DHL's figure, and the tie. */
interface SheetSeams {
  toggleSuggestion(suggestion: DhlSuggestionDto): void;
  pickedIds(): number[];
  sumLine(): string;
  offersTake(): boolean;
  take: { set(on: boolean): void };
  tie(): Promise<void>;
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
  ...over,
});

const offer = (orders: DhlSuggestedOrderDto[]): DhlSuggestionDto => ({
  orders,
  name: 'Same',
  cityAgrees: true,
  amountAgrees: false,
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
  orderIds: [],
  waitReason: 'NoOrder',
  waitOrderNumber: null,
  best: null,
});

async function render(doorAmount: number) {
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
      }),
      {
        provide: OrderTrackingService,
        useValue: {
          getDhlParcelSuggestions: () => of([offer([first]), offer([transfer])]),
          getTrackedOrders: vi.fn(),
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
  return { sheet: fixture.componentInstance as unknown as SheetSeams, fixture, tieDhlParcel, tied };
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
});
