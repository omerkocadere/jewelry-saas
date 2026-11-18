import { TestBed } from '@angular/core/testing';
import type { TrackedOrderListItemDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, throwError, type Observable } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { OrderTermsPanel } from './order-terms-panel';

/** The panel's own methods and signals, which a template reaches and a spec has to as well. */
interface Internals {
  setShipAfter(date: Date | null): void;
  setUrgent(urgent: boolean): void;
  setMarked(marked: boolean): void;
  shown(): { shipAfter: Date | null; urgent: boolean; marked: boolean };
  locked(): boolean;
}

/** What the panel hands the confirm dialog — the answer is the spec's to give. */
type Confirm = (
  operation: () => Observable<unknown>,
  options: { message: string; onSuccess?: () => void; onDismiss?: () => void },
) => void;

const order = (over: Partial<TrackedOrderListItemDto> = {}): TrackedOrderListItemDto =>
  ({
    id: 7,
    kind: 'NewSale',
    status: 'Open',
    specialShipDate: null,
    isUrgent: false,
    markedUpdatedAt: null,
    note: 'Görsel atılacak',
    paymentNote: 'Görselden sonra havale',
    ...over,
  }) as TrackedOrderListItemDto;

async function render(
  held = order(),
  update = vi.fn<(id: number, body: unknown) => Observable<undefined>>(() => of(undefined)),
  busy = false,
  mark = vi.fn<(id: number, body: unknown) => Observable<undefined>>(() => of(undefined)),
  { web = false, confirm = vi.fn<Confirm>() } = {},
) {
  await TestBed.configureTestingModule({
    imports: [OrderTermsPanel],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      {
        provide: OrderTrackingService,
        useValue: { updateTrackedOrderTerms: update, markTrackedOrderUpdated: mark },
      },
      { provide: ConfirmDialogHelper, useValue: { confirmAction: confirm } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(OrderTermsPanel);
  fixture.componentRef.setInput('order', held);
  fixture.componentRef.setInput('busy', busy);
  fixture.componentRef.setInput('web', web);
  const saved = vi.fn();
  fixture.componentInstance.saved.subscribe(saved);
  fixture.detectChanges();
  await fixture.whenStable();

  return { panel: fixture.componentInstance as unknown as Internals, update, mark, saved, confirm };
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

    panel.setUrgent(true);
    expect(panel.shown().urgent).toBe(true);

    await vi.waitFor(() => expect(refused).toHaveBeenCalled());
    await vi.waitFor(() => expect(panel.shown().urgent).toBe(false));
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

  // "Güncellendi" is the order's own mark, not one of its terms: its own call, and nothing of the terms sent.
  it('marks the order on the tap, through its own call', async () => {
    const { panel, update, mark, saved } = await render();

    panel.setMarked(true);

    await vi.waitFor(() => expect(saved).toHaveBeenCalledTimes(1));
    expect(mark).toHaveBeenCalledWith(7, { id: 7, marked: true });
    expect(update).not.toHaveBeenCalled();
    expect(panel.shown().marked).toBe(true);
  });

  it('shows the mark the order holds, and puts it back when the server refuses', async () => {
    const refused = vi.fn<(id: number, body: unknown) => Observable<never>>(() =>
      throwError(() => new Error('refused')),
    );
    const { panel, saved } = await render(
      order({ markedUpdatedAt: '2026-10-20T10:00:00+03:00' }),
      undefined,
      false,
      refused,
    );
    expect(panel.shown().marked).toBe(true);

    panel.setMarked(false);

    await vi.waitFor(() => expect(refused).toHaveBeenCalledWith(7, { id: 7, marked: false }));
    await vi.waitFor(() => expect(panel.shown().marked).toBe(true));
    expect(saved).not.toHaveBeenCalled();
  });

  // Off on a web order hands it back to ikas, whose next change of it rewrites what the tenant set right: the tenant is
  // told before it is sent. Declined, nothing is sent and the switch is on again.
  it('asks before taking a web order’s mark off, and keeps it when declined', async () => {
    const confirm = vi.fn<Confirm>((_, options) => options.onDismiss?.());
    const { panel, mark, saved } = await render(
      order({ markedUpdatedAt: '2026-10-20T10:00:00+03:00' }),
      undefined,
      false,
      undefined,
      { web: true, confirm },
    );

    panel.setMarked(false);

    expect(confirm).toHaveBeenCalledTimes(1);
    expect(confirm.mock.calls[0][1].message).toBe('orderTracking.web.unmarkRewrites');
    expect(mark).not.toHaveBeenCalled();
    expect(saved).not.toHaveBeenCalled();
    expect(panel.shown().marked).toBe(true);
  });

  it('takes a web order’s mark off once the tenant confirms it', async () => {
    const confirm = vi.fn<Confirm>((operation, options) =>
      operation().subscribe(() => options.onSuccess?.()),
    );
    const { panel, mark, saved } = await render(
      order({ markedUpdatedAt: '2026-10-20T10:00:00+03:00' }),
      undefined,
      false,
      undefined,
      { web: true, confirm },
    );

    panel.setMarked(false);

    expect(mark).toHaveBeenCalledWith(7, { id: 7, marked: false });
    expect(saved).toHaveBeenCalledTimes(1);
    expect(panel.shown().marked).toBe(false);
  });

  it('asks nothing when a web order is marked, or a WhatsApp order’s mark comes off', async () => {
    const web = await render(order(), undefined, false, undefined, { web: true });
    web.panel.setMarked(true);
    await vi.waitFor(() => expect(web.saved).toHaveBeenCalledTimes(1));
    expect(web.confirm).not.toHaveBeenCalled();

    TestBed.resetTestingModule();
    const typed = await render(order({ markedUpdatedAt: '2026-10-20T10:00:00+03:00' }));
    typed.panel.setMarked(false);
    await vi.waitFor(() => expect(typed.saved).toHaveBeenCalledTimes(1));
    expect(typed.confirm).not.toHaveBeenCalled();
    expect(typed.mark).toHaveBeenCalledWith(7, { id: 7, marked: false });
  });
});
