import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type {
  PaginatedListOfTrackedOrderListItemDto,
  TrackedOrderListItemDto,
  WhatsAppCustomerDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { CustomerDrawer } from './customer-drawer';

const customer: WhatsAppCustomerDto = {
  id: 3,
  customerName: 'Ayşe Yılmaz',
  phone: '5321234567',
  city: null,
  district: null,
  addressLine: null,
  note: null,
  key: 'k3',
  orderCount: 2,
  returnCount: 0,
  allOrders: 2,
};

const order = {
  id: 5,
  number: 1005,
  status: 'Open',
  orderedAt: '2026-10-20T10:00:00Z',
  total: 1500,
  lines: [],
  duplicates: [{ id: 6, number: 1006, kind: 'NewSale', status: 'Open' }],
} as unknown as TrackedOrderListItemDto;

async function render(isMobile = false) {
  const page: PaginatedListOfTrackedOrderListItemDto = {
    items: [order],
    pageNumber: 1,
    totalPages: 1,
    totalCount: 1,
    hasPreviousPage: false,
    hasNextPage: false,
  } as PaginatedListOfTrackedOrderListItemDto;
  TestBed.configureTestingModule({
    imports: [CustomerDrawer],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: OrderTrackingService,
        useValue: {
          getWhatsAppCustomer: () => of(customer),
          getTrackedOrders: () => of(page),
        },
      },
      { provide: NavigationStore, useValue: { isMobile: signal(isMobile) } },
      { provide: ConfirmDialogHelper, useValue: {} },
      { provide: ToastHelper, useValue: {} },
    ],
  });
  const fixture = TestBed.createComponent(CustomerDrawer);
  const opened = vi.fn();
  fixture.componentInstance.orderOpened.subscribe(opened);
  fixture.componentRef.setInput('customerId', customer.id);
  const settle = async () => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();
  await vi.waitFor(async () => {
    await settle();
    expect(document.querySelector('app-duplicate-icon')).not.toBeNull();
  });
  return { opened, settle };
}

describe('CustomerDrawer — an order row', () => {
  // The drawer and the popover place themselves with media queries; jsdom has none.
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

  // A tap on "Mükerrer olabilir" opens its words; the order under it stays shut. A tap elsewhere on the row opens it.
  it('opens the order on a tap, but not on a tap on its duplicate icon', async () => {
    const { opened, settle } = await render();

    document.querySelector<HTMLButtonElement>('app-duplicate-icon button')!.click();
    await settle();
    expect(opened).not.toHaveBeenCalled();

    document.querySelector<HTMLElement>('tr.cursor-pointer td:last-child')!.click();
    expect(opened).toHaveBeenCalledWith(order.id);
  });

  // On a phone the row is no button around the icon — a button in a button is no control a screen reader can name. The
  // row's tap is a button of its own stretched under the row, and the icon sits above it.
  it('on a phone, opens the order from the row, and keeps the icon out of the row button', async () => {
    const { opened, settle } = await render(true);
    const icon = document.querySelector<HTMLElement>('app-duplicate-icon')!;

    expect(icon.parentElement!.closest('a, button')).toBeNull();

    icon.querySelector('button')!.click();
    await settle();
    expect(opened).not.toHaveBeenCalled();

    const row = icon.closest('li')!;
    const open = row.querySelector<HTMLButtonElement>(':scope > button')!;
    expect(open.textContent).toContain('#1005');
    open.click();
    expect(opened).toHaveBeenCalledWith(order.id);
  });
});
