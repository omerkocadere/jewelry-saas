import { TestBed } from '@angular/core/testing';
import type { TrackedOrderDetailDto, TrackedOrderListItemDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderNotesPanel } from './order-notes-panel';

const detail = (
  notes: Partial<{
    paymentNote: string;
    note: string;
    customerNote: string;
    giftNote: string;
  }> = {},
  status: TrackedOrderListItemDto['status'] = 'Open',
): TrackedOrderDetailDto =>
  ({
    order: {
      id: 7,
      kind: 'ResendAfterReturn',
      status,
      specialShipDate: '2026-10-30',
      isUrgent: true,
      paymentNote: notes.paymentNote ?? null,
      note: notes.note ?? null,
    },
    customerNote: notes.customerNote ?? null,
    giftNote: notes.giftNote ?? null,
  }) as unknown as TrackedOrderDetailDto;

async function render(held: TrackedOrderDetailDto) {
  const update = vi.fn<(id: number, body: unknown, options?: unknown) => Observable<undefined>>(
    () => of(undefined),
  );
  await TestBed.configureTestingModule({
    imports: [OrderNotesPanel],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: { updateTrackedOrderTerms: update } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(OrderNotesPanel);
  fixture.componentRef.setInput('detail', held);
  const saved = vi.fn();
  fixture.componentInstance.saved.subscribe(saved);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const host = fixture.nativeElement as HTMLElement;
  return {
    host,
    update,
    saved,
    settle,
    /** The drawer reads the order again — after a piece moved to a stage, say: the same order, a new object. */
    reread: (next: TrackedOrderDetailDto) => fixture.componentRef.setInput('detail', next),
    pencil: () =>
      host.querySelector<HTMLButtonElement>('button[aria-label="orderTracking.notes.edit"]'),
    boxes: () => [...host.querySelectorAll<HTMLTextAreaElement>('textarea')],
    form: () => host.querySelector<HTMLFormElement>('form'),
    labels: () => [...host.querySelectorAll('dt')].map((dt) => dt.textContent?.trim()),
  };
}

/** Types into a box as a person would, so the form behind it hears it. */
function type(box: HTMLTextAreaElement, value: string): void {
  box.value = value;
  box.dispatchEvent(new Event('input', { bubbles: true }));
}

describe('OrderNotesPanel', () => {
  it('lists the notes that hold something, the shop’s own two first, each by name', async () => {
    const { labels } = await render(
      detail({
        note: 'Görsel atılacak',
        paymentNote: 'Havale bekleniyor',
        giftNote: 'Mutlu yıllar',
      }),
    );

    expect(labels()).toEqual([
      'orderTracking.field.paymentNote',
      'orderTracking.field.note',
      'orderTracking.field.giftNote',
    ]);
  });

  it('says so when there is no note, and still offers the pencil', async () => {
    const { host, pencil } = await render(detail());

    expect(host.textContent).toContain('orderTracking.detail.noNotes');
    expect(pencil()).not.toBeNull();
  });

  it('offers no pencil on a cancelled order', async () => {
    const { pencil } = await render(detail({ note: 'x' }, 'Cancelled'));

    expect(pencil()).toBeNull();
  });

  it('turns the shop’s two notes into boxes in place and keeps the customer’s read-only below', async () => {
    const { pencil, boxes, labels, settle } = await render(
      detail({ paymentNote: 'Havale', note: 'Görsel', customerNote: 'Hızlı olsun' }),
    );

    pencil()!.click();
    await settle();

    expect(boxes().map((box) => box.value)).toEqual(['Havale', 'Görsel']);
    expect(labels()).toEqual(['orderTracking.field.customerNote']);
  });

  it('saves both notes trimmed, with the order’s other values beside them, and closes', async () => {
    const { pencil, boxes, form, update, saved, settle, host } = await render(
      detail({ paymentNote: 'Havale', note: 'Görsel' }),
    );

    pencil()!.click();
    await settle();
    type(boxes()[0], '  Havale geldi  ');
    type(boxes()[1], '   ');
    await settle();
    form()!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));

    await vi.waitFor(() => expect(saved).toHaveBeenCalledTimes(1));
    expect(update).toHaveBeenCalledWith(
      7,
      {
        id: 7,
        kind: 'ResendAfterReturn',
        specialShipDate: '2026-10-30',
        isUrgent: true,
        note: null,
        paymentNote: 'Havale geldi',
      },
      expect.anything(),
    );
    await settle();
    expect(host.querySelector('form')).toBeNull();
  });

  it('keeps what is typed when the order is read again while the boxes are open', async () => {
    const held = detail({ note: 'Görsel' });
    const { pencil, boxes, reread, settle } = await render(held);

    pencil()!.click();
    await settle();
    type(boxes()[1], 'Görsel atıldı, onay bekleniyor');
    await settle();
    reread({ ...held, order: { ...held.order } });
    await settle();

    expect(boxes()[1].value).toBe('Görsel atıldı, onay bekleniyor');
  });

  it('lets Escape close the edit without letting it reach the drawer behind', async () => {
    const { pencil, form, host, settle } = await render(detail({ note: 'Görsel' }));
    const reachedTheDrawer = vi.fn();
    document.addEventListener('keydown', reachedTheDrawer);

    pencil()!.click();
    await settle();
    form()!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
    document.removeEventListener('keydown', reachedTheDrawer);

    expect(host.querySelector('form')).toBeNull();
    expect(reachedTheDrawer).not.toHaveBeenCalled();
  });
});
