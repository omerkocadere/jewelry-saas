import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { InvoicingService } from '@core/api/invoicing/invoicing.service';
import { IkasConnectionService } from '@core/api/ikas-connection/ikas-connection.service';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type {
  GetIkasOrderCountsParams,
  GetIkasOrdersParams,
  IkasConnectionDto,
  IkasOrderDetailDto,
  UserProfileDto,
} from '@core/api/models';
import { AppRoles } from '@core/constants';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { MessageService } from 'primeng/api';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { OrderInvoiceMove } from '@shared/marketplace/ikas-order-drawer/ikas-order-drawer';
import { IkasOrders } from './ikas-orders';

const CONNECTED: IkasConnectionDto = {
  isConnected: true,
  clientIdHint: '5ce015a2…',
  verifiedAt: '2026-09-30T22:42:31Z',
  requiresReconnect: false,
};

const NO_ORDERS = {
  pageNumber: 1,
  pageSize: 25,
  totalPages: 0,
  totalCount: 0,
  hasPreviousPage: false,
  hasNextPage: false,
  items: [],
};

/** The form the page edits, as the test drives it. */
type Field<T> = () => { value: { set(v: T): void }; disabled(): boolean };
interface Filters {
  period: { preset: Field<string>; range: Field<(Date | null)[] | null> };
  packageStatus: Field<string | null>;
  search: Field<string>;
}

/** Thursday 1 October 2026: its day, its last three, its Monday-to-Sunday week, its month. */
const COUNTED_ON_OCT_1 = [
  '2026-10-01/2026-10-01',
  '2026-09-29/2026-10-01',
  '2026-09-28/2026-10-04',
  '2026-10-01/2026-10-31',
];

/**
 * The orders list asks ikas as the filters change. The period is the list's tab, so picking one asks at
 * once; what is typed or chosen inside the panel waits out the debounce. The counts beside the periods
 * follow the search and the status — never the period they sit beside — so they cost one call per
 * question, not one per click.
 */
describe('IkasOrders', () => {
  let asked: GetIkasOrdersParams[];
  let counted: GetIkasOrderCountsParams[];
  /** Set when a test needs ikas to have matched more than a search may read. */
  let scanLimit: number | null;

  beforeEach(() => {
    vi.useFakeTimers();
    // A Thursday, mid-morning, in the tenant's calendar.
    vi.setSystemTime(new Date(2026, 9, 1, 10, 0));
    asked = [];
    counted = [];
    scanLimit = null;

    TestBed.configureTestingModule({
      imports: [IkasOrders],
      providers: [
        providePrimeNG({}),
        provideRouter([]),
        provideTranslocoTesting(),
        // The order drawer can confirm an invoice, and its confirm reports through the app's toasts.
        MessageService,
        // The owner's banner reads the invoicing mode and the tab counts the orders left without an
        // invoice; these tests sign in as staff, who ask neither.
        { provide: InvoicingService, useValue: { getInvoicingSettings: () => of(null) } },
        { provide: MarketplaceInvoicingService, useValue: {} },
        { provide: IkasConnectionService, useValue: { getIkasConnection: () => of(CONNECTED) } },
        {
          provide: MarketplaceIkasService,
          useValue: {
            getIkasOrders: (params: GetIkasOrdersParams) => {
              asked.push(params);
              return of({ ...NO_ORDERS, searchScanLimit: scanLimit });
            },
            getIkasOrderCounts: (params: GetIkasOrderCountsParams) => {
              counted.push(params);
              return of({ periods: [7, 61, 61, 7].map((count) => ({ count })) });
            },
          },
        },
      ],
    });
    TestBed.inject(SessionStore).setUser({
      id: 1,
      email: 'u@example.com',
      roles: [AppRoles.StoreStaff],
      enabledModules: ['Marketplace'],
    } as unknown as UserProfileDto);
  });

  afterEach(() => vi.useRealTimers());

  async function render() {
    const fixture = TestBed.createComponent(IkasOrders);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();
    const filters = (fixture.componentInstance as unknown as { filterForm: Filters }).filterForm;
    const flush = async (ms = 0) => {
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };
    const settle = () => flush(600);
    const el = fixture.nativeElement as HTMLElement;
    // A keystroke into the box, as a reader makes it: the filter panel waits out only those.
    const type = async (text: string) => {
      const box = el.querySelector('input[type=search]') as HTMLInputElement;
      box.value = text;
      box.dispatchEvent(new InputEvent('input', { bubbles: true }));
      await flush(100);
    };
    return { fixture, filters, flush, settle, el, type };
  }

  it('opens on the last three days, and counts the four periods, once each', async () => {
    const { el } = await render();

    expect(asked).toHaveLength(1);
    expect(asked[0]).toMatchObject({ From: '2026-09-29', To: '2026-10-01', PageNumber: 1 });
    expect(counted).toEqual([{ Periods: COUNTED_ON_OCT_1 }]);
    expect(el.textContent).toContain('61');
  });

  it('asks for a picked period at once, and leaves the counts alone', async () => {
    const { filters, flush } = await render();

    filters.period.preset().value.set('today');
    await flush();

    expect(asked.slice(1)).toEqual([
      expect.objectContaining({ From: '2026-10-01', To: '2026-10-01' }),
    ]);
    expect(counted).toHaveLength(1);
  });

  it('asks the list and the counts again, once, for a parcel state', async () => {
    const { filters, settle } = await render();

    filters.packageStatus().value.set('DELIVERED');
    await settle();

    expect(asked.slice(1)).toEqual([
      expect.objectContaining({ From: '2026-09-29', PackageStatus: 'DELIVERED' }),
    ]);
    expect(counted.slice(1)).toEqual([{ Periods: COUNTED_ON_OCT_1, PackageStatus: 'DELIVERED' }]);
  });

  it('asks once for a typed name, not once per key — over every day, with no counts for the periods', async () => {
    const { filters, type, settle } = await render();

    for (const typed of ['B', 'Ba', 'Baş', 'Başak']) await type(typed);
    await settle();

    expect(asked.slice(1)).toEqual([
      expect.objectContaining({ SearchTerm: 'Başak', From: undefined, To: undefined }),
    ]);
    // The periods are not offered while searching, so nothing is counted for them.
    expect(counted.slice(1)).toEqual([]);
    expect(filters.period.preset().disabled()).toBe(true);
  });

  it('gives the periods back, and counts them again, once the search is cleared', async () => {
    const { filters, settle } = await render();

    filters.search().value.set('4155');
    await settle();
    filters.search().value.set('');
    await settle();

    expect(asked.at(-1)).toEqual(expect.objectContaining({ From: '2026-09-29', To: '2026-10-01' }));
    expect(counted).toHaveLength(2);
    expect(filters.period.preset().disabled()).toBe(false);
  });

  it('waits for both ends of a hand-picked range, and keeps the list it has meanwhile', async () => {
    const { filters, settle } = await render();

    filters.period.preset().value.set('custom');
    await settle();
    filters.period.range().value.set([new Date(2026, 8, 20), null]);
    await settle();
    expect(asked).toHaveLength(1);

    filters.period.range().value.set([new Date(2026, 8, 20), new Date(2026, 8, 25)]);
    await settle();
    expect(asked.slice(1)).toEqual([
      expect.objectContaining({ From: '2026-09-20', To: '2026-09-25' }),
    ]);
    expect(counted).toHaveLength(1);
  });

  it('asks both again, once each, on refresh', async () => {
    const { el, settle } = await render();

    (el.querySelector('[aria-label="common.refresh"]') as HTMLElement).click();
    await settle();

    expect(asked).toHaveLength(2);
    expect(counted).toHaveLength(2);
  });

  /** The list's own retry, after a failure, asks the counts again with it — not only the panel's refresh. */
  it('asks the counts again when the list is retried', async () => {
    const { fixture, settle } = await render();

    (fixture.componentInstance as unknown as { orders: { retry(): void } }).orders.retry();
    await settle();

    expect(asked).toHaveLength(2);
    expect(counted).toHaveLength(2);
  });

  /** Where a search matched that the row cannot show is the server's answer; the row prints it. */
  it("lays an invoice the drawer moved over the order's row, without asking for a page again", async () => {
    const order = {
      id: 'o-7',
      orderNumber: '3980',
      orderedAt: '2026-10-01T07:00:00Z',
      status: 'CREATED',
      paymentStatus: 'PAID',
      packageStatus: 'UNFULFILLED',
      totalFinalPrice: 1550,
      currencyCode: 'TRY',
      customerName: 'Dilara Yıldız',
      isCorporate: false,
      invoiceCount: 0,
      customerPhone: null,
      customerEmail: null,
      invoice: null,
    };
    const service = TestBed.inject(MarketplaceIkasService) as unknown as {
      getIkasOrders: (params: GetIkasOrdersParams) => unknown;
    };
    service.getIkasOrders = (params) => {
      asked.push(params);
      return of({ ...NO_ORDERS, totalCount: 1, totalPages: 1, items: [order] });
    };
    const { fixture, settle } = await render();
    const page = fixture.componentInstance as unknown as {
      rows: () => {
        order: { id: string };
        invoiceTag: { severity: string } | null;
        invoiceKind: string | null;
      }[];
      invoiceMoved(move: OrderInvoiceMove): void;
    };
    expect(page.rows()[0].invoiceTag).toBeNull();
    expect(page.rows()[0].invoiceKind).toBeNull();
    const askedBefore = asked.length;

    // A phone's list is pages 1..N: asking again for the last of them would not reach this row.
    page.invoiceMoved({
      orderId: 'o-7',
      order: {
        invoices: [],
        invoice: { status: 'Issued', mode: 'Simulation', kind: 'EInvoice' },
      } as unknown as IkasOrderDetailDto,
    });
    await settle();

    expect(page.rows()[0].invoiceTag?.severity).toBe('success');
    // Said beside the tag, as the invoice was drawn: e-Fatura here, not the e-Arşiv most orders get.
    expect(page.rows()[0].invoiceKind).toBe('invoicing.kind.EInvoice');
    expect(asked.length).toBe(askedBefore);
  });

  /**
   * "Ödeme bekleniyor" alone cannot tell a courier who collects from a transfer not yet in — and a paid
   * order is still a parcel to send. The row keeps all three, whatever the payment says.
   */
  it('shows an order its parcel, its payment and how it is paid — paid or not', async () => {
    const order = (id: string, paymentStatus: string, paymentMethod: string | null) => ({
      id,
      orderNumber: id,
      orderedAt: '2026-10-01T07:00:00Z',
      status: 'CREATED',
      paymentStatus,
      paymentMethod,
      packageStatus: 'READY_FOR_SHIPMENT',
      totalFinalPrice: 1377.5,
      currencyCode: 'TRY',
      customerName: 'Seval Demirci',
      isCorporate: false,
      invoiceCount: 0,
      customerPhone: null,
      customerEmail: null,
      invoice: null,
    });
    const service = TestBed.inject(MarketplaceIkasService) as unknown as {
      getIkasOrders: (params: GetIkasOrdersParams) => unknown;
    };
    service.getIkasOrders = () =>
      of({
        ...NO_ORDERS,
        totalCount: 3,
        totalPages: 1,
        items: [
          order('4481', 'PAID', 'CREDIT_CARD'),
          order('4480', 'WAITING', 'CASH_ON_DELIVERY'),
          order('4479', 'PAID', null),
        ],
      });
    const { fixture, el, settle } = await render();
    await settle();
    const page = fixture.componentInstance as unknown as {
      rows: () => {
        paymentTag: { label: string } | null;
        packageTag: unknown;
        paymentMethod: string | null;
      }[];
    };

    const [paid, unpaid, noMethod] = page.rows();
    expect(paid.paymentMethod).toBe('marketplace.ikas.paymentMethod.CREDIT_CARD');
    expect(unpaid.paymentMethod).toBe('marketplace.ikas.paymentMethod.CASH_ON_DELIVERY');
    expect(noMethod.paymentMethod).toBeNull();
    for (const row of page.rows()) {
      expect(row.packageTag).not.toBeNull();
      expect(row.paymentTag).not.toBeNull();
    }
    // The paid order is not reduced to its parcel any more: its payment is on screen too.
    for (const text of [
      'marketplace.ikas.packageStatus.READY_FOR_SHIPMENT',
      'marketplace.ikas.paymentStatus.PAID',
      'marketplace.ikas.paymentStatus.WAITING',
      'marketplace.ikas.paymentMethod.CREDIT_CARD',
      'marketplace.ikas.paymentMethod.CASH_ON_DELIVERY',
      'marketplace.ikas.paymentMethodLabel',
    ])
      expect(el.textContent).toContain(text);
  });

  it('points at the phone a search matched', async () => {
    const { el, filters, settle } = await render();

    const ayse = {
      id: 'o-1',
      orderNumber: '3950',
      orderedAt: '2026-10-01T07:00:00Z',
      status: 'CREATED',
      paymentStatus: 'PAID',
      packageStatus: 'UNFULFILLED',
      totalFinalPrice: 100,
      currencyCode: 'TRY',
      customerName: 'Ayşe Yılmaz',
      isCorporate: false,
      invoiceCount: 0,
      customerPhone: '+905323200741',
      customerEmail: null,
      matchedOn: 'Phone',
    };
    const service = TestBed.inject(MarketplaceIkasService) as unknown as {
      getIkasOrders: (params: GetIkasOrdersParams) => unknown;
    };
    service.getIkasOrders = (params) => {
      asked.push(params);
      return of({ ...NO_ORDERS, totalCount: 1, totalPages: 1, items: [ayse] });
    };

    filters.search().value.set('3200');
    await settle();

    expect(el.querySelector('.pi-phone')).not.toBeNull();
  });

  it('moves to the new day on a refresh past midnight', async () => {
    const { el, settle } = await render();

    vi.setSystemTime(new Date(2026, 9, 2, 0, 30));
    (el.querySelector('[aria-label="common.refresh"]') as HTMLElement).click();
    await settle();

    expect(asked.slice(1)).toEqual([
      expect.objectContaining({ From: '2026-09-30', To: '2026-10-02' }),
    ]);
    expect(counted.slice(1)).toEqual([
      {
        Periods: [
          '2026-10-02/2026-10-02',
          '2026-09-30/2026-10-02',
          '2026-09-28/2026-10-04',
          '2026-10-01/2026-10-31',
        ],
      },
    ]);
  });

  /**
   * A search of several words reads every page of its rarest word, up to a limit. Past it the list is not
   * complete, and the screen says so — never a list that only looks complete.
   */
  it('says when a search was broader than it could read', async () => {
    const { el, filters, settle } = await render();
    expect(el.textContent).not.toContain('marketplace.ikas.searchTooBroad');

    scanLimit = 200;
    filters.search().value.set('ayşe yılmaz');
    await settle();

    expect(el.textContent).toContain('marketplace.ikas.searchTooBroad');
  });

  /**
   * The owner's three lists — the orders, the ones left without an invoice, the invoiced ones ikas closed —
   * each counted on its tab, and both counts asked again the moment the server answers the drawer's command —
   * not once more when the drawer has read the order back from ikas, which only the Siparişler row needs.
   */
  it("gives the owner three counted lists, and counts them again as the drawer's command is answered", async () => {
    TestBed.inject(SessionStore).setUser({
      id: 1,
      email: 'owner@example.com',
      roles: [AppRoles.TenantAdmin],
      enabledModules: ['Marketplace'],
    } as unknown as UserProfileDto);
    const countsAsked: string[] = [];
    const lists = TestBed.inject(MarketplaceInvoicingService) as unknown as Record<
      string,
      (params: unknown) => unknown
    >;
    lists['getUnresolvedOrderInvoices'] = () => {
      countsAsked.push('unresolved');
      return of({ ...NO_ORDERS, totalCount: 3 });
    };
    lists['getClosedOrderInvoices'] = () => {
      countsAsked.push('closed');
      return of({ ...NO_ORDERS, totalCount: 1 });
    };
    const { fixture, settle } = await render();
    const page = fixture.componentInstance as unknown as {
      viewOptions: () => { value: string; label: string }[];
      invoiceRecorded(): void;
      invoiceMoved(move: OrderInvoiceMove): void;
    };

    expect(page.viewOptions().map((option) => option.value)).toEqual([
      'orders',
      'unresolved',
      'closed',
    ]);
    expect(page.viewOptions()[2].label).toBe('invoicing.closed.title');
    expect(countsAsked.sort()).toEqual(['closed', 'unresolved']);

    page.invoiceRecorded();
    await settle();

    expect(countsAsked.sort()).toEqual(['closed', 'closed', 'unresolved', 'unresolved']);

    page.invoiceMoved({ orderId: 'o-7', order: null });
    await settle();

    expect(countsAsked).toHaveLength(4);
  });

  /** Last year in one tap, from the range picker's own bar — no paging back twelve months. */
  it('picks a whole range from a shortcut, and asks for it once', async () => {
    const { fixture, settle } = await render();

    (fixture.componentInstance as unknown as { pickRange(shortcut: string): void }).pickRange(
      'lastYear',
    );
    await settle();

    expect(asked.slice(1)).toEqual([
      expect.objectContaining({ From: '2025-01-01', To: '2025-12-31' }),
    ]);
  });
});
