import { TestBed } from '@angular/core/testing';
import type {
  OrderPaymentMethod,
  OrderPaymentStatus,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { of, throwError, type Observable } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { OrderPaymentPanel } from './order-payment-panel';

interface Internals {
  setStatus(status: OrderPaymentStatus | null): void;
  setMethod(method: OrderPaymentMethod | null): void;
  shown(): {
    method: OrderPaymentMethod | null;
    status: OrderPaymentStatus | null;
    remaining: number | null;
  };
  showsRemaining(): boolean;
  setRemaining(amount: number | null): void;
  commitRemaining(): void;
}

const order = (over: Partial<TrackedOrderListItemDto> = {}): TrackedOrderListItemDto =>
  ({
    id: 7,
    status: 'Open',
    channel: 'WhatsApp',
    total: 1000,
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
  {
    confirmFirst = false,
    confirm = vi.fn<Confirm>(),
    dhlOn = false,
    held = order(),
    remaining = 0 as number | null,
    toast = { error: vi.fn() },
  } = {},
) {
  await TestBed.configureTestingModule({
    imports: [OrderPaymentPanel],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: { updateTrackedOrderPayment: update } },
      { provide: ConfirmDialogHelper, useValue: { confirmAction: confirm } },
      { provide: ToastHelper, useValue: toast },
      { provide: OrderTrackingLookups, useValue: { setup: () => ({ dhl: { on: dhlOn } }) } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(OrderPaymentPanel);
  fixture.componentRef.setInput('order', held);
  fixture.componentRef.setInput('remainingCollection', remaining);
  fixture.componentRef.setInput('confirmFirst', confirmFirst);
  const saved = vi.fn();
  fixture.componentInstance.saved.subscribe(saved);
  fixture.detectChanges();
  await fixture.whenStable();
  return {
    panel: fixture.componentInstance as unknown as Internals,
    update,
    saved,
    confirm,
    toast,
  };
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
      remainingCollection: 0,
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
      remainingCollection: null,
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

  // Kalan tahsilat: what DHL collects at the door, asked of a WhatsApp order paid by bank transfer while DHL's Excel is on.
  it('shows Kalan tahsilat only for a bank-transfer WhatsApp order while DHL is on', async () => {
    const shown = async (options: Parameters<typeof render>[1]) => {
      TestBed.resetTestingModule();
      return (await render(undefined, options)).panel.showsRemaining();
    };

    expect(await shown({ dhlOn: true })).toBe(true);
    expect(await shown({ dhlOn: false })).toBe(false);
    expect(await shown({ dhlOn: true, held: order({ channel: 'Web' }) })).toBe(false);
    expect(await shown({ dhlOn: true, held: order({ paymentMethod: 'CreditCard' }) })).toBe(false);
  });

  it('saves what is left to collect once it is typed, with the method and the state', async () => {
    const { panel, update, saved } = await render(undefined, { dhlOn: true });

    panel.setRemaining(300);
    expect(update).not.toHaveBeenCalled();
    panel.commitRemaining();

    expect(update).toHaveBeenCalledWith(7, {
      id: 7,
      paymentMethod: 'BankTransfer',
      paymentStatus: 'Awaiting',
      remainingCollection: 300,
    });
    await vi.waitFor(() => expect(saved).toHaveBeenCalled());
  });

  it('sends nothing when the figure is left as it was, or cleared', async () => {
    const { panel, update } = await render(undefined, { dhlOn: true, remaining: 250 });

    panel.commitRemaining();
    panel.setRemaining(null);
    panel.commitRemaining();

    expect(update).not.toHaveBeenCalled();
    expect(panel.shown().remaining).toBe(250);
  });

  // The order's total is known here: a figure above it is told so and put back without asking the server.
  it('refuses a figure above the order’s total before asking the server', async () => {
    const { panel, update, toast } = await render(undefined, { dhlOn: true, remaining: 250 });

    panel.setRemaining(1000.01);
    panel.commitRemaining();

    expect(update).not.toHaveBeenCalled();
    expect(toast.error).toHaveBeenCalledWith('orderTracking.error.remainingAboveTotal');
    expect(panel.shown().remaining).toBe(250);

    // The total itself is the most it can be.
    panel.setRemaining(1000);
    panel.commitRemaining();
    expect(update).toHaveBeenCalledTimes(1);
  });

  it('puts the old figure back when the server refuses', async () => {
    const { panel } = await render(
      vi.fn(() => throwError(() => new Error('400'))),
      { dhlOn: true, remaining: 250 },
    );

    panel.setRemaining(5000);
    panel.commitRemaining();

    await vi.waitFor(() => expect(panel.shown().remaining).toBe(250));
  });

  it('starts at 0 when the method becomes bank transfer, and sends none when it stops being one', async () => {
    const cash = order({ paymentMethod: 'CashOnDelivery' });
    const becoming = await render(undefined, { dhlOn: true, held: cash, remaining: null });
    becoming.panel.setMethod('BankTransfer');
    expect(becoming.update).toHaveBeenCalledWith(7, {
      id: 7,
      paymentMethod: 'BankTransfer',
      paymentStatus: 'Awaiting',
      remainingCollection: 0,
    });

    TestBed.resetTestingModule();
    const leaving = await render(undefined, { dhlOn: true, remaining: 250 });
    leaving.panel.setMethod('CashOnDelivery');
    expect(leaving.update).toHaveBeenCalledWith(7, {
      id: 7,
      paymentMethod: 'CashOnDelivery',
      paymentStatus: 'Awaiting',
      remainingCollection: null,
    });
  });

  it('sends none on a web order, whose server refuses one', async () => {
    const { panel, update } = await render(undefined, {
      dhlOn: true,
      held: order({ channel: 'Web' }),
      remaining: null,
    });

    panel.setStatus('Received');

    expect(update).toHaveBeenCalledWith(7, {
      id: 7,
      paymentMethod: 'BankTransfer',
      paymentStatus: 'Received',
      remainingCollection: null,
    });
  });
});
