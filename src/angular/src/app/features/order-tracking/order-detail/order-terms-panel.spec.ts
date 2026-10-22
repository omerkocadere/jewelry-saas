import { TestBed } from '@angular/core/testing';
import type { OrderKind, TrackedOrderListItemDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { of, throwError, type Observable } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { OrderTermsPanel } from './order-terms-panel';

/** The panel's own methods and signals, which a template reaches and a spec has to as well. */
interface Internals {
  setKind(kind: OrderKind): void;
  setShipAfter(date: Date | null): void;
  setUrgent(urgent: boolean): void;
  shown(): { kind: OrderKind; shipAfter: Date | null; urgent: boolean };
  locked(): boolean;
}

const order = (over: Partial<TrackedOrderListItemDto> = {}): TrackedOrderListItemDto =>
  ({
    id: 7,
    kind: 'NewSale',
    status: 'Open',
    specialShipDate: null,
    isUrgent: false,
    note: 'Görsel atılacak',
    paymentNote: 'Görselden sonra havale',
    ...over,
  }) as TrackedOrderListItemDto;

async function render(
  held = order(),
  update = vi.fn<(id: number, body: unknown) => Observable<undefined>>(() => of(undefined)),
  busy = false,
) {
  await TestBed.configureTestingModule({
    imports: [OrderTermsPanel],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: { updateTrackedOrderTerms: update } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(OrderTermsPanel);
  fixture.componentRef.setInput('order', held);
  fixture.componentRef.setInput('busy', busy);
  const saved = vi.fn();
  fixture.componentInstance.saved.subscribe(saved);
  fixture.detectChanges();
  await fixture.whenStable();

  return { panel: fixture.componentInstance as unknown as Internals, update, saved };
}

describe('OrderTermsPanel', () => {
  // The date picker asks the browser for media queries as it opens; jsdom has none.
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

  it('saves a change at once, with the order’s other values beside it', async () => {
    const { panel, update, saved } = await render();

    panel.setUrgent(true);

    await vi.waitFor(() => expect(saved).toHaveBeenCalledTimes(1));
    expect(update).toHaveBeenCalledWith(7, {
      id: 7,
      kind: 'NewSale',
      specialShipDate: null,
      isUrgent: true,
      note: 'Görsel atılacak',
      paymentNote: 'Görselden sonra havale',
    });
    expect(panel.shown().urgent).toBe(true);
  });

  it('sends a ship-after day as a date, and clearing it as nothing', async () => {
    const { panel, update, saved } = await render(order({ specialShipDate: '2026-10-25' }));

    panel.setShipAfter(new Date(2026, 9, 30));
    await vi.waitFor(() => expect(saved).toHaveBeenCalledTimes(1));
    panel.setShipAfter(null);
    await vi.waitFor(() => expect(saved).toHaveBeenCalledTimes(2));

    const sent = update.mock.calls.map(
      ([, body]) => (body as { specialShipDate: string | null }).specialShipDate,
    );
    expect(sent).toEqual(['2026-10-30', null]);
  });

  it('puts the control back to what the order holds when the server refuses', async () => {
    const refused = vi.fn<(id: number, body: unknown) => Observable<never>>(() =>
      throwError(() => new Error('refused')),
    );
    const { panel, saved } = await render(order(), refused);

    panel.setKind('ResendAfterReturn');
    expect(panel.shown().kind).toBe('ResendAfterReturn');

    await vi.waitFor(() => expect(refused).toHaveBeenCalled());
    await vi.waitFor(() => expect(panel.shown().kind).toBe('NewSale'));
    expect(saved).not.toHaveBeenCalled();
  });

  it('is closed to change on a cancelled order', async () => {
    const { panel } = await render(order({ status: 'Cancelled' }));

    expect(panel.locked()).toBe(true);
  });

  it('waits while the order is read again, so a second change never sends the old values', async () => {
    const { panel } = await render(order(), undefined, true);

    expect(panel.locked()).toBe(true);
  });
});
