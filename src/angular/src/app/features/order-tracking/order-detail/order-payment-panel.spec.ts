import { TestBed } from '@angular/core/testing';
import type {
  OrderPaymentMethod,
  OrderPaymentStatus,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { of, throwError, type Observable } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { OrderPaymentPanel } from './order-payment-panel';

interface Internals {
  setStatus(status: OrderPaymentStatus | null): void;
  setMethod(method: OrderPaymentMethod | null): void;
  shown(): { method: OrderPaymentMethod | null; status: OrderPaymentStatus | null };
}

const order = (over: Partial<TrackedOrderListItemDto> = {}): TrackedOrderListItemDto =>
  ({
    id: 7,
    status: 'Open',
    paymentMethod: 'BankTransfer',
    paymentStatus: 'Awaiting',
    ...over,
  }) as TrackedOrderListItemDto;

async function render(
  update = vi.fn<(id: number, body: unknown) => Observable<undefined>>(() => of(undefined)),
) {
  await TestBed.configureTestingModule({
    imports: [OrderPaymentPanel],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: { updateTrackedOrderPayment: update } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(OrderPaymentPanel);
  fixture.componentRef.setInput('order', order());
  fixture.componentRef.setInput('editable', true);
  const saved = vi.fn();
  fixture.componentInstance.saved.subscribe(saved);
  fixture.detectChanges();
  await fixture.whenStable();
  return { panel: fixture.componentInstance as unknown as Internals, update, saved };
}

describe('OrderPaymentPanel', () => {
  beforeAll(() => {
    Object.defineProperty(document.defaultView, 'matchMedia', {
      writable: true,
      value: (query: string) => ({
        matches: false,
        media: query,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
      }),
    });
  });

  it('sends the method and the state together, and says it was saved', async () => {
    const { panel, update, saved } = await render();

    panel.setStatus('Received');
    await Promise.resolve();

    expect(update).toHaveBeenCalledWith(7, {
      id: 7,
      paymentMethod: 'BankTransfer',
      paymentStatus: 'Received',
    });
    await vi.waitFor(() => expect(saved).toHaveBeenCalled());
  });

  it('puts the old state back when the server refuses', async () => {
    const { panel } = await render(vi.fn(() => throwError(() => new Error('409'))));

    panel.setStatus('Received');

    await vi.waitFor(() => expect(panel.shown().status).toBe('Awaiting'));
  });
});
