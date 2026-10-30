import { TestBed } from '@angular/core/testing';
import type {
  OrderPaymentMethod,
  OrderPaymentStatus,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper } from '@core/ui';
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

/** What the panel hands the confirm dialog — the answer is the spec's to give. */
type Confirm = (
  operation: () => Observable<unknown>,
  options: { message: string; onSuccess?: () => void; onDismiss?: () => void },
) => void;

async function render(
  update = vi.fn<(id: number, body: unknown) => Observable<undefined>>(() => of(undefined)),
  { confirmFirst = false, confirm = vi.fn<Confirm>() } = {},
) {
  await TestBed.configureTestingModule({
    imports: [OrderPaymentPanel],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: { updateTrackedOrderPayment: update } },
      { provide: ConfirmDialogHelper, useValue: { confirmAction: confirm } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(OrderPaymentPanel);
  fixture.componentRef.setInput('order', order());
  fixture.componentRef.setInput('confirmFirst', confirmFirst);
  const saved = vi.fn();
  fixture.componentInstance.saved.subscribe(saved);
  fixture.detectChanges();
  await fixture.whenStable();
  return { panel: fixture.componentInstance as unknown as Internals, update, saved, confirm };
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

  // A web order not yet marked: the first change of the method marks it, so the tenant is told before it is sent.
  // Declined, nothing is sent and the box shows what the order holds again.
  it('asks before the first method change of an unmarked web order, and keeps the value when declined', async () => {
    const confirm = vi.fn<Confirm>((_, options) => options.onDismiss?.());
    const { panel, update, saved } = await render(undefined, { confirmFirst: true, confirm });

    panel.setMethod('CreditCard');

    expect(confirm).toHaveBeenCalledTimes(1);
    expect(confirm.mock.calls[0][1].message).toBe('orderTracking.web.marksOnSave');
    expect(update).not.toHaveBeenCalled();
    expect(saved).not.toHaveBeenCalled();
    expect(panel.shown().method).toBe('BankTransfer');
  });

  it('sends the change once the tenant confirms it', async () => {
    const confirm = vi.fn<Confirm>((operation, options) =>
      operation().subscribe(() => options.onSuccess?.()),
    );
    const { panel, update, saved } = await render(undefined, { confirmFirst: true, confirm });

    panel.setMethod('CreditCard');

    expect(update).toHaveBeenCalledWith(7, {
      id: 7,
      paymentMethod: 'CreditCard',
      paymentStatus: 'Awaiting',
    });
    expect(saved).toHaveBeenCalledTimes(1);
    expect(panel.shown().method).toBe('CreditCard');
  });

  // Whether the money came is the tenant's own record, which ikas never writes: it marks nothing, so nothing is asked.
  it('saves the payment state of an unmarked web order without asking', async () => {
    const { panel, update, confirm } = await render(undefined, { confirmFirst: true });

    panel.setStatus('Received');

    expect(confirm).not.toHaveBeenCalled();
    expect(update).toHaveBeenCalledTimes(1);
  });

  it('saves without asking on a WhatsApp order', async () => {
    const { panel, update, confirm } = await render();

    panel.setStatus('Received');

    expect(confirm).not.toHaveBeenCalled();
    expect(update).toHaveBeenCalledTimes(1);
  });
});
