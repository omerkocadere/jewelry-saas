import { signal, type WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type {
  PaginatedListOfTrackedOrderListItemDto,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { OrderArrivals } from '@core/services/order-arrivals';
import { NavigationStore, SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { EMPTY, NEVER, of } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { OrderList } from './order-list';

/** The list's own methods and signals, which its template reaches and a spec has to as well. */
interface Internals {
  openRow(event: MouseEvent, orderId: number): void;
  openOrderId: WritableSignal<number | null>;
}

function render() {
  // What the list draws is its children's business: here the desk row's click alone.
  TestBed.overrideComponent(OrderList, { set: { imports: [], template: '' } });
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: OrderTrackingService,
        useValue: {
          getOrderTrackingSetup: () => NEVER,
          getTurkeyPlaces: () => NEVER,
          getTrackedOrders: () => NEVER,
        },
      },
      { provide: OrderArrivals, useValue: { arrived$: EMPTY, resynced$: EMPTY } },
      { provide: ToastHelper, useValue: {} },
      { provide: SessionStore, useValue: { isTenantAdmin: signal(true) } },
      { provide: NavigationStore, useValue: { isMobile: signal(false) } },
    ],
  });
  const fixture = TestBed.createComponent(OrderList);
  return fixture.componentInstance as unknown as Internals;
}

/** A click on the desk row, landing on the element `selector` picks in a row holding a duplicate icon. */
function clickOn(selector: string): MouseEvent {
  const row = document.createElement('tr');
  row.innerHTML =
    '<td><a>#1005</a><app-duplicate-icon><button><i></i></button></app-duplicate-icon></td><td>Ayşe</td>';
  const event = new MouseEvent('click', { bubbles: true });
  row.querySelector(selector)!.dispatchEvent(event);
  return event;
}

describe('OrderList — a desk row', () => {
  // A tap on "Mükerrer olabilir" opens its words; the order under it stays shut. A click elsewhere on the row opens it.
  it('opens the order on a click, but not on a click on its duplicate icon', () => {
    const list = render();

    list.openRow(clickOn('app-duplicate-icon i'), 5);
    expect(list.openOrderId()).toBeNull();

    list.openRow(clickOn('td:last-child'), 5);
    expect(list.openOrderId()).toBe(5);
  });
});

const sold = {
  id: 5,
  number: 1005,
  customerName: 'Ayşe Yılmaz',
  status: 'Open',
  kind: 'NewSale',
  channel: 'Whatsapp',
  customerOrderCount: 1,
  district: 'Çankaya',
  city: 'Ankara',
  lines: [],
  duplicates: [{ id: 6, number: 1006, kind: 'NewSale', status: 'Open' }],
} as unknown as TrackedOrderListItemDto;

/** The list on a phone, drawn from its real template with one order that may be a duplicate. */
async function renderOnPhone() {
  const page = {
    items: [sold],
    pageNumber: 1,
    totalPages: 1,
    totalCount: 1,
    hasPreviousPage: false,
    hasNextPage: false,
  } as PaginatedListOfTrackedOrderListItemDto;
  TestBed.configureTestingModule({
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: OrderTrackingService,
        useValue: {
          // Answered, not pending: a request left open would keep the fixture from ever settling.
          getOrderTrackingSetup: () => of({ kinds: [], stages: [], status: {} }),
          getTurkeyPlaces: () => of([]),
          getTrackedOrders: () => of(page),
        },
      },
      {
        provide: OrderArrivals,
        useValue: { arrived$: EMPTY, resynced$: EMPTY, soundOn: signal(false) },
      },
      { provide: ToastHelper, useValue: {} },
      { provide: SessionStore, useValue: { isTenantAdmin: signal(true) } },
      { provide: NavigationStore, useValue: { isMobile: signal(true) } },
    ],
  });
  const fixture = TestBed.createComponent(OrderList);
  const settle = async () => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await vi.waitFor(async () => {
    await settle();
    expect(document.querySelector('app-duplicate-icon')).not.toBeNull();
  });
  return {
    list: fixture.componentInstance as unknown as Internals,
    icon: document.querySelector<HTMLElement>('app-duplicate-icon')!,
    settle,
  };
}

describe('OrderList — a phone row', () => {
  // The panels and the popover place themselves with media queries; jsdom has none.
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

  // The row's tap is the order's link stretched under it. The icon is a button, and a button in a link — or a link in a
  // button — is no control a screen reader can name: it sits beside the link, above it, and a tap on it opens only its
  // words.
  it('keeps the duplicate icon out of the row link, and a tap on it opens no order', async () => {
    const { list, icon, settle } = await renderOnPhone();

    expect(icon.parentElement!.closest('a, button')).toBeNull();

    const link = icon.closest('div.relative')!.querySelector<HTMLAnchorElement>(':scope > a')!;
    expect(link).not.toBeNull();
    expect(link.contains(icon)).toBe(false);
    expect(link.getAttribute('href')).toBe('/order-tracking?order=5');

    const tap = new MouseEvent('click', { bubbles: true, cancelable: true });
    icon.querySelector('button')!.dispatchEvent(tap);
    await settle();
    expect(tap.defaultPrevented).toBe(false);
    expect(list.openOrderId()).toBeNull();

    link.click();
    expect(list.openOrderId()).toBe(5);
  });
});
