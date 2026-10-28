import type { HttpContext } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { TrackedOrderDetailDto, TrackedOrderListItemDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { providePrimeNG } from 'primeng/config';
import { of, Subject, throwError, type Observable } from 'rxjs';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { OrderCompareDialog } from './order-compare-dialog';

// jsdom has no `ResizeObserver`, which PrimeNG's frozen column asks for as it is drawn. Nothing here is resized, so one
// that never reports is the whole of it.
vi.stubGlobal(
  'ResizeObserver',
  class {
    readonly observe = vi.fn();
    readonly unobserve = vi.fn();
    readonly disconnect = vi.fn();
  },
);

const detail = (
  id: number,
  number: number,
  over: Partial<TrackedOrderListItemDto> = {},
): TrackedOrderDetailDto =>
  ({
    order: {
      id,
      number,
      channel: 'Web',
      externalOrderNumber: String(2700 + number),
      status: 'Open',
      orderedAt: '2026-10-21T09:00:00Z',
      customerName: 'Ayşe Yılmaz',
      phone: '05321112233',
      city: 'İstanbul',
      district: 'Kadıköy',
      total: 1500,
      paymentMethod: 'CashOnDelivery',
      paymentStatus: null,
      note: null,
      paymentNote: null,
      giftNote: null,
      trackingNumber: null,
      duplicates: [],
      lines: [
        {
          id: id * 10,
          productName: 'İsim kolye',
          quantity: 1,
          thumbnailUrl: null,
          imageUrl: null,
          personalization: 'Ali',
          figure: null,
          chainType: null,
          size: null,
          plating: 'Altın',
          stoneStyle: null,
          designTemplate: null,
          fontByImage: false,
          extraOptions: [],
        },
      ],
      ...over,
    },
    addressLine: 'Moda Cad. 5',
    customerNote: null,
    carrier: null,
  }) as unknown as TrackedOrderDetailDto;

/** The order on screen, with `others` as its possible duplicates. */
const current = (...others: TrackedOrderDetailDto[]) => {
  const d = detail(1, 1006);
  return {
    ...d,
    order: {
      ...d.order,
      duplicates: others.map((o) => ({
        id: o.order.id,
        number: o.order.number,
        status: o.order.status,
        orderedAt: o.order.orderedAt,
      })),
    },
  };
};

type Get = (id: number, options?: { context?: HttpContext }) => Observable<TrackedOrderDetailDto>;

async function render(order: TrackedOrderDetailDto, get: Get, visible = true, settled = true) {
  const getTrackedOrder = vi.fn(get);
  await TestBed.configureTestingModule({
    imports: [OrderCompareDialog],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: { getTrackedOrder } },
      { provide: NavigationStore, useValue: { isMobile: signal(false) } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(OrderCompareDialog);
  fixture.componentRef.setInput('current', order);
  fixture.componentRef.setInput('visible', visible);
  const settle = async () => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  // A read still on its way keeps the fixture from ever being stable: then it is drawn, not waited for.
  if (settled) await settle();
  else fixture.detectChanges();
  const panel = () => document.body.querySelector<HTMLElement>('[role="dialog"]');
  return { getTrackedOrder, panel, settle };
}

describe('OrderCompareDialog', () => {
  afterEach(() => TestBed.resetTestingModule());

  // The order on screen first, then every other one, however many: each a column headed by its number, its channel,
  // its state and — the others — a link that opens it in a tab of its own.
  it('lays the order on screen and every other order side by side, each read once', async () => {
    const others = [
      detail(2, 1010),
      detail(3, 666),
      detail(4, 659, { channel: 'WhatsApp', externalOrderNumber: null }),
    ];
    const byId = new Map(others.map((o) => [o.order.id, o]));
    const { panel, getTrackedOrder } = await render(current(...others), (id) => of(byId.get(id)!));

    expect(getTrackedOrder.mock.calls.map(([id]) => id)).toEqual([2, 3, 4]);
    expect(panel()!.textContent).toContain('orderTracking.compare.title');
    const heads = [...panel()!.querySelectorAll<HTMLElement>('th[data-order]')];
    expect(heads.map((th) => th.querySelector('[data-number]')!.textContent!.trim())).toEqual([
      '#1006',
      '#1010',
      '#666',
      '#659',
    ]);
    expect(heads[1].querySelector('[data-channel]')!.textContent!.replace(/\s+/g, ' ').trim()).toBe(
      'orderTracking.channel.Web 3710',
    );
    expect(heads[3].querySelector('[data-channel]')!.textContent!.trim()).toBe(
      'orderTracking.channel.WhatsApp',
    );
    expect(heads[0].querySelector('a')).toBeNull();
    expect(heads.slice(1).map((th) => th.querySelector('a')!.textContent)).toEqual(
      Array(3).fill(expect.stringContaining('orderTracking.compare.open')),
    );
    // Every row has a cell under each order.
    for (const row of panel()!.querySelectorAll('tbody tr'))
      expect(row.querySelectorAll('td[data-cell]')).toHaveLength(4);
    expect(panel()!.textContent).not.toContain('·');
  });

  // A cell that is not what the order on screen says is marked twice: the warning colour and an icon named "Farklı".
  it('marks the cells that differ from the order on screen with colour and a named icon', async () => {
    const other = detail(2, 1010, { customerName: 'Mehmet Kaya', total: 1500 });
    const { panel } = await render(current(other), () => of(other));

    const marked = [...panel()!.querySelectorAll<HTMLElement>('td[data-differs]')];
    expect(marked.map((cell) => cell.closest('tr')!.dataset['row'])).toEqual(['customer']);
    expect(marked[0].classList).toContain('text-accent-warn');
    const icon = marked[0].querySelector('i.pi-exclamation-circle')!;
    expect(icon.getAttribute('aria-label')).toBe('orderTracking.compare.different');
    expect(panel()!.querySelectorAll('i.pi-exclamation-circle')).toHaveLength(1);
  });

  // A new browser tab, the list opening on that order there (`?order=`): the comparison stays where it is.
  it('opens another order in a new tab, on the list that shows it in its drawer', async () => {
    const other = detail(2, 1010);
    const { panel } = await render(current(other), () => of(other));

    const link = panel()!.querySelector<HTMLAnchorElement>('th[data-order] a')!;
    expect(link.getAttribute('href')).toBe('/order-tracking?order=2');
    expect(link.getAttribute('target')).toBe('_blank');
    expect(link.getAttribute('rel')).toBe('noopener');
    expect(link.classList).toContain('p-button');
    // Said to a screen reader, which cannot see the tab open.
    expect(link.querySelector('.sr-only')!.textContent).toContain('orderTracking.compare.newTab');
  });

  // Each row is named by its label cell, held on the left while the columns scroll — the table the one scroller, so
  // the orders' heads stay above the rows too.
  it('names every row by its label cell, the table scrolling inside its own height', async () => {
    const other = detail(2, 1010);
    const { panel } = await render(current(other), () => of(other));

    const labels = [...panel()!.querySelectorAll<HTMLElement>('tbody tr td:first-child')];
    expect(labels).toHaveLength(12);
    expect(labels.every((cell) => cell.getAttribute('role') === 'rowheader')).toBe(true);
    expect(labels[0].classList).toContain('border-surface');
    expect(
      panel()!.querySelector<HTMLElement>('.p-datatable-table-container')!.style.maxHeight,
    ).not.toBe('');
  });

  // "Görsele göre punta" on a piece, as the drawer shows it — and a piece with it differs from one without.
  it('shows "görsele göre punta" on a piece and marks it when the other order lacks it', async () => {
    const mine = current(detail(2, 1010));
    const withFont = {
      ...mine,
      order: { ...mine.order, lines: [{ ...mine.order.lines[0], fontByImage: true }] },
    };
    const other = detail(2, 1010);
    const { panel } = await render(withFont, () => of(other));

    const pieces = [
      ...panel()!.querySelectorAll<HTMLElement>('tr[data-row="products"] td[data-cell]'),
    ];
    expect(pieces[0].textContent).toContain('orderTracking.field.fontByImage');
    expect(pieces[1].textContent).not.toContain('orderTracking.field.fontByImage');
    expect(pieces[1].hasAttribute('data-differs')).toBe(true);
  });

  it('shows a skeleton while the other orders are read', async () => {
    const pending = new Subject<TrackedOrderDetailDto>();
    const { panel } = await render(current(detail(2, 1010)), () => pending, true, false);

    expect(panel()!.querySelector('p-skeleton')).not.toBeNull();
    expect(panel()!.querySelector('th[data-order]')).toBeNull();
  });

  // The dialog says it failed itself, with a retry — so the request is told not to say it again.
  it('says a failed read with a retry, the request kept quiet', async () => {
    let fail = true;
    const other = detail(2, 1010);
    const { panel, getTrackedOrder, settle } = await render(current(other), () =>
      fail ? throwError(() => new Error('down')) : of(other),
    );

    expect(getTrackedOrder.mock.calls[0][1]?.context).toBeDefined();
    expect(panel()!.querySelector('app-load-error')).not.toBeNull();
    fail = false;
    [...panel()!.querySelectorAll('button')]
      .find((b) => b.textContent!.includes('common.retry'))!
      .click();
    await settle();

    expect(panel()!.querySelector('app-load-error')).toBeNull();
    expect(panel()!.querySelectorAll('th[data-order]')).toHaveLength(2);
  });

  it('reads nothing while it is closed', async () => {
    const { getTrackedOrder } = await render(
      current(detail(2, 1010)),
      () => of(detail(2, 1010)),
      false,
    );

    expect(getTrackedOrder).not.toHaveBeenCalled();
  });
});
