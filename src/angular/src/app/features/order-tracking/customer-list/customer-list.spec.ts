import { Component, input, model, output, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import type { OrderCustomerDto, PaginatedListOfOrderCustomerDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { CustomerDrawer } from '../customer-drawer/customer-drawer';
import { OrderDetail } from '../order-detail/order-detail';
import { CustomerDialog } from './customer-dialog';
import { CustomerList } from './customer-list';

// The page's drawers and dialog are their own specs' business: here they stand in by selector.
@Component({ selector: 'app-customer-dialog', template: '' })
class DialogStub {
  readonly visible = model(false);
  readonly customer = input<unknown>();
  readonly saved = output();
  readonly openExisting = output<number>();
}

@Component({ selector: 'app-customer-drawer', template: '' })
class DrawerStub {
  readonly customerId = model<number | null>(null);
  readonly orderOpened = output<number>();
  readonly listRequested = output<string>();
  readonly changed = output();
}

@Component({ selector: 'app-order-detail', template: '' })
class DetailStub {
  readonly orderId = model<number | null>(null);
  readonly stages = input<unknown>();
  readonly noteChoices = input<unknown>();
  readonly changed = output();
  readonly customerOpened = output<number>();
}

@Component({ template: '' })
class OrdersPage {}

const customer = (over: Partial<OrderCustomerDto>): OrderCustomerDto => ({
  id: 3,
  key: 'k3',
  name: 'Ayşe Yılmaz',
  phone: '5321234567',
  city: null,
  district: null,
  addressLine: null,
  orderCount: 2,
  returnCount: 0,
  allOrders: 2,
  lastOrderedAt: null,
  hasDuplicates: false,
  ...over,
});

const twice = customer({ hasDuplicates: true });
const once = customer({ id: 4, key: 'k4', name: 'Can Demir' });

async function render(isMobile: boolean) {
  const page = {
    items: [twice, once],
    pageNumber: 1,
    totalPages: 1,
    totalCount: 2,
    hasPreviousPage: false,
    hasNextPage: false,
  } as PaginatedListOfOrderCustomerDto;
  TestBed.overrideComponent(CustomerList, {
    remove: { imports: [CustomerDialog, CustomerDrawer, OrderDetail] },
    add: { imports: [DialogStub, DrawerStub, DetailStub] },
  });
  TestBed.configureTestingModule({
    providers: [
      providePrimeNG({}),
      provideRouter([{ path: 'order-tracking', component: OrdersPage }]),
      provideTranslocoTesting(),
      {
        provide: OrderTrackingService,
        useValue: {
          getOrderCustomers: () => of(page),
          getTurkeyPlaces: () => of([]),
          getOrderTrackingSetup: () => of({ stages: [] }),
        },
      },
      { provide: NavigationStore, useValue: { isMobile: signal(isMobile) } },
      { provide: ConfirmDialogHelper, useValue: {} },
      { provide: ToastHelper, useValue: {} },
    ],
  });
  const fixture = TestBed.createComponent(CustomerList);
  const host = fixture.nativeElement as HTMLElement;
  const settle = async () => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await vi.waitFor(async () => {
    await settle();
    expect(host.textContent).toContain('Can Demir');
  });
  const marks = () =>
    [...host.querySelectorAll<HTMLAnchorElement>('a')].filter(
      (a) => a.getAttribute('aria-label') === 'orderTracking.duplicate.filter',
    );
  const drawer = () =>
    fixture.debugElement.query(By.directive(DrawerStub)).componentInstance as DrawerStub;
  return { host, marks, drawer, settle };
}

describe('CustomerList — a customer with an order that may be taken twice', () => {
  // PrimeNG's table and tooltip read media queries; jsdom has none.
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

  for (const [screen, isMobile] of [
    ['phone', true],
    ['desk', false],
  ] as const) {
    it(`marks them by the name, a link to their duplicates in the list (${screen})`, async () => {
      const { host, marks } = await render(isMobile);

      expect(marks()).toHaveLength(1);
      const [mark] = marks();
      expect(mark.getAttribute('href')).toBe('/order-tracking?customer=k3&duplicates=1');
      // By the name, and inside no other control: a link in a button is no control a screen reader can name.
      expect(mark.parentElement!.textContent).toContain('Ayşe Yılmaz');
      expect(mark.parentElement!.closest('a, button')).toBeNull();
      // Not a row action: the four stay four.
      expect(host.querySelectorAll('.pi-clone')).toHaveLength(1);
      expect(host.querySelectorAll('[aria-label="orderTracking.customers.edit"]')).toHaveLength(2);
    });
  }

  it('opens the list from the mark, not the customer under it (desk)', async () => {
    const { marks, drawer, settle } = await render(false);

    marks()[0].click();
    await settle();

    expect(drawer().customerId()).toBeNull();
  });
});
