import { By } from '@angular/platform-browser';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { InvoicingService } from '@core/api/invoicing/invoicing.service';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import type { GetInvoicesParams, InvoiceListItemDto, UserProfileDto } from '@core/api/models';
import { AppRoles } from '@core/constants';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { MessageService } from 'primeng/api';
import { providePrimeNG } from 'primeng/config';
import { NEVER, of } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { IkasOrderDrawer } from '@shared/marketplace/ikas-order-drawer/ikas-order-drawer';
import { InvoiceList } from './invoice-list';

const NO_INVOICES = {
  pageNumber: 1,
  pageSize: 25,
  totalPages: 0,
  totalCount: 0,
  hasPreviousPage: false,
  hasNextPage: false,
  items: [],
};

/** One invoice row: an online order's by default, a fiş's when `saleDocumentId` is given. */
function invoice(over: Partial<InvoiceListItemDto> = {}): InvoiceListItemDto {
  return {
    id: 1,
    source: 'ChannelOrder',
    sourceNumber: 'ORD-1001',
    saleDocumentId: null,
    externalOrderId: 'ikas-order-1',
    mode: 'Live',
    status: 'Issued',
    kind: 'EArchive',
    origin: 'Automatic',
    invoiceNumber: 'KS2026000001',
    buyerIsCompany: false,
    total: 100,
    at: '2026-10-20T10:00:00Z',
    errorCode: null,
    closure: null,
    ...over,
  } as InvoiceListItemDto;
}

/** The form the page edits, as the test drives it. */
interface Filters {
  kind: () => { value: { set(v: 'EArchive' | 'EInvoice' | null): void } };
}

/** The invoice list asks the server as its filters change; the kind is one of them. */
describe('InvoiceList', () => {
  let asked: GetInvoicesParams[];
  let rows: InvoiceListItemDto[];
  let ikasOrderReads: string[];

  beforeEach(() => {
    vi.useFakeTimers();
    asked = [];
    rows = [];
    ikasOrderReads = [];

    TestBed.configureTestingModule({
      imports: [InvoiceList],
      providers: [
        providePrimeNG({}),
        provideRouter([]),
        provideTranslocoTesting(),
        // The order drawer can confirm an invoice, and its confirm reports through the app's toasts.
        MessageService,
        {
          provide: InvoicingService,
          useValue: {
            getInvoices: (params: GetInvoicesParams) => {
              asked.push(params);
              return of({ ...NO_INVOICES, totalCount: rows.length, items: rows });
            },
          },
        },
        {
          // The drawer's own read: a request that never answers, so the drawer stays a blank shell.
          provide: MarketplaceIkasService,
          useValue: {
            getIkasOrder: (id: string) => {
              ikasOrderReads.push(id);
              return NEVER;
            },
          },
        },
      ],
    });
    TestBed.inject(SessionStore).setUser({
      id: 1,
      email: 'u@example.com',
      roles: [AppRoles.TenantAdmin],
      enabledModules: ['Core', 'Marketplace'],
    } as unknown as UserProfileDto);
  });

  afterEach(() => vi.useRealTimers());

  async function render() {
    const fixture = TestBed.createComponent(InvoiceList);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();
    const filters = (fixture.componentInstance as unknown as { filterForm: Filters }).filterForm;
    const settle = async () => {
      await vi.advanceTimersByTimeAsync(600);
      fixture.detectChanges();
    };
    const component = fixture.componentInstance as unknown as {
      statusOptions: () => { value: string }[];
    };
    return {
      fixture,
      filters,
      settle,
      options: component.statusOptions().map((o) => o.value),
    };
  }

  it('stops the number box at the longest number the server takes, rather than lose the list to a 400', async () => {
    const { fixture } = await render();
    const box = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(
      'input[type="search"]',
    );

    expect(box?.maxLength).toBe(32);
  });

  it('offers one "Kesildi" — sent and issued are the same to the owner — and the held orders', async () => {
    const { options } = await render();

    expect(options).toContain('Issued');
    expect(options).toContain('Deferred');
    // The server refuses `Sent`: choosing Issued already lists both.
    expect(options).not.toContain('Sent');
    expect(options.filter((status) => status === 'Issued')).toHaveLength(1);
  });

  it('reads both kinds until one is picked, then asks for that kind alone — and for both again once cleared', async () => {
    const { filters, settle } = await render();
    expect(asked).toHaveLength(1);
    expect(asked[0].Kind).toBeUndefined();

    filters.kind().value.set('EInvoice');
    await settle();
    expect(asked.slice(1)).toEqual([expect.objectContaining({ Kind: 'EInvoice' })]);

    filters.kind().value.set(null);
    await settle();
    expect(asked.slice(2)).toEqual([expect.objectContaining({ Kind: undefined })]);
  });

  /** The component's protected surface the tests drive. */
  interface Page {
    open(row: { invoice: InvoiceListItemDto }): void;
  }

  function drawerOf(fixture: ReturnType<typeof TestBed.createComponent<InvoiceList>>) {
    return fixture.debugElement.query(By.directive(IkasOrderDrawer))
      .componentInstance as IkasOrderDrawer;
  }

  it("opens an order's drawer on Faturalar without leaving it", async () => {
    rows = [invoice()];
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(InvoiceList);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();
    expect(drawerOf(fixture).orderId()).toBeNull();

    (fixture.componentInstance as unknown as Page).open({ invoice: rows[0] });
    fixture.detectChanges();

    expect(drawerOf(fixture).orderId()).toBe('ikas-order-1');
    expect(navigate).not.toHaveBeenCalled();
  });

  it('still opens a fiş on its own screen', async () => {
    rows = [invoice({ source: 'SaleDocument', saleDocumentId: 42, externalOrderId: null })];
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(InvoiceList);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);

    (fixture.componentInstance as unknown as Page).open({ invoice: rows[0] });
    fixture.detectChanges();

    expect(navigate).toHaveBeenCalledWith(['/sales', 42]);
    expect(drawerOf(fixture).orderId()).toBeNull();
  });

  it("asks the invoice list again once the drawer moved an order's invoice", async () => {
    rows = [invoice()];
    const fixture = TestBed.createComponent(InvoiceList);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();
    const before = asked.length;

    drawerOf(fixture).changed.emit({ orderId: 'ikas-order-1', order: null });
    await vi.advanceTimersByTimeAsync(600);

    expect(asked.length).toBeGreaterThan(before);
  });

  it('reads nothing from ikas until an order is opened', async () => {
    rows = [invoice()];
    const fixture = TestBed.createComponent(InvoiceList);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();
    expect(ikasOrderReads).toEqual([]);

    (fixture.componentInstance as unknown as Page).open({ invoice: rows[0] });
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);

    expect(ikasOrderReads).toEqual(['ikas-order-1']);
  });
});
