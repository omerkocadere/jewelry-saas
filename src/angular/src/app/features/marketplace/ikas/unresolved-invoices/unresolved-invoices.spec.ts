import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type { GetUnresolvedOrderInvoicesParams, UnresolvedOrderInvoiceDto } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UnresolvedInvoices } from './unresolved-invoices';

const REFUSED: UnresolvedOrderInvoiceDto = {
  id: 11,
  orderId: 'o-1045',
  orderNumber: '1045',
  status: 'Failed',
  origin: 'Manual',
  errorCode: 'PayFlex.Rejected',
  errorMessage: 'VKN geçersiz',
  closure: null,
  total: 1550,
  at: '2026-09-30T08:15:00Z',
};

const UNISSUABLE: UnresolvedOrderInvoiceDto = {
  ...REFUSED,
  id: 12,
  orderId: 'o-1046',
  orderNumber: '1046',
  status: 'Unissuable',
  errorCode: 'Invoicing.Invoice.UnsupportedCurrency',
  errorMessage: null,
};

/** Refused once by PayFlex; ikas has since refunded part of the order. */
const PARTLY_REFUNDED: UnresolvedOrderInvoiceDto = {
  ...REFUSED,
  id: 13,
  orderId: 'o-1047',
  orderNumber: '1047',
  closure: 'PartiallyRefunded',
};

/** Recorded by the automatic run, which met the order already closed in part — before any closure was recorded. */
const RECORDED_PARTLY_CLOSED: UnresolvedOrderInvoiceDto = {
  ...UNISSUABLE,
  id: 14,
  orderId: 'o-1048',
  orderNumber: '1048',
  errorCode: 'Invoicing.Order.PartlyClosed',
};

/** The form the tab edits, as the test drives it. */
type Field<T> = () => { value: { set(v: T): void } };
interface Filters {
  period: { preset: Field<string>; range: Field<(Date | null)[] | null> };
  kind: Field<string | null>;
  search: Field<string>;
}

/**
 * "Kesilemeyenler" — the orders tab's shape: a filter panel (status, period, order number), a table on a
 * desk and cards on a phone. The period is the list's tab, so picking one asks at once; the status and the
 * number wait out the debounce. It opens on every order left without an invoice — the count on its tab.
 */
describe('UnresolvedInvoices', () => {
  let asked: GetUnresolvedOrderInvoicesParams[];

  beforeEach(() => {
    vi.useFakeTimers();
    // A Thursday, mid-morning, in the shop's calendar.
    vi.setSystemTime(new Date(2026, 9, 1, 10, 0));
    asked = [];
  });

  afterEach(() => vi.useRealTimers());

  async function render({ mobile = false, items = [REFUSED, UNISSUABLE] } = {}) {
    TestBed.configureTestingModule({
      imports: [UnresolvedInvoices],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        { provide: NavigationStore, useValue: { isMobile: signal(mobile) } },
        {
          provide: MarketplaceInvoicingService,
          useValue: {
            getUnresolvedOrderInvoices: (params: GetUnresolvedOrderInvoicesParams) => {
              asked.push(params);
              return of({
                pageNumber: 1,
                pageSize: 25,
                totalPages: 1,
                totalCount: items.length,
                hasPreviousPage: false,
                hasNextPage: false,
                items,
              });
            },
          },
        },
      ],
    });

    const fixture = TestBed.createComponent(UnresolvedInvoices);
    const opened: string[] = [];
    fixture.componentInstance.opened.subscribe((id) => opened.push(id));
    const flush = async (ms = 0) => {
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };
    fixture.detectChanges();
    await flush();

    const filters = (fixture.componentInstance as unknown as { query: { form: Filters } }).query
      .form;
    const el = fixture.nativeElement as HTMLElement;
    const clear = async () => {
      (el.querySelector('[aria-label="common.clearFilters"]') as HTMLElement).click();
      await flush(600);
    };
    return { filters, el, opened, flush, settle: () => flush(600), clear };
  }

  it('opens on every order left without an invoice: no period, no status, no number', async () => {
    await render();

    expect(asked).toHaveLength(1);
    expect(asked[0]).toMatchObject({ PageNumber: 1 });
    expect(asked[0].Status).toBeUndefined();
    expect(asked[0].From).toBeUndefined();
    expect(asked[0].To).toBeUndefined();
    expect(asked[0].SearchTerm).toBeUndefined();
  });

  it('sends a picked status, and drops it on clear', async () => {
    const { filters, settle, clear } = await render();

    filters.kind().value.set('Unissuable');
    await settle();
    expect(asked.at(-1)).toMatchObject({ Status: 'Unissuable' });

    await clear();
    expect(asked.at(-1)!.Status).toBeUndefined();
  });

  it('asks for a picked period at once, and for every day again on "Tümü"', async () => {
    const { filters, flush } = await render();

    filters.period.preset().value.set('today');
    await flush();
    expect(asked.at(-1)).toMatchObject({ From: '2026-10-01', To: '2026-10-01' });

    filters.period.preset().value.set('all');
    await flush();
    expect(asked.at(-1)!.From).toBeUndefined();
    expect(asked.at(-1)!.To).toBeUndefined();
  });

  it('waits for both ends of a hand-picked range', async () => {
    const { filters, settle } = await render();

    filters.period.preset().value.set('custom');
    filters.period.range().value.set([new Date(2026, 8, 20), null]);
    await settle();
    expect(asked).toHaveLength(1);

    filters.period.range().value.set([new Date(2026, 8, 20), new Date(2026, 8, 25)]);
    await settle();
    expect(asked.slice(1)).toEqual([
      expect.objectContaining({ From: '2026-09-20', To: '2026-09-25' }),
    ]);
  });

  it('asks once for a typed order number, trimmed, and drops it on clear', async () => {
    const { filters, flush, settle, clear } = await render();

    for (const typed of ['1', '10', '104 ']) {
      filters.search().value.set(typed);
      await flush(100);
    }
    await settle();
    expect(asked.slice(1)).toEqual([expect.objectContaining({ SearchTerm: '104' })]);

    await clear();
    expect(asked.at(-1)!.SearchTerm).toBeUndefined();
  });

  it('lists the orders in a table on a desk — number, status and why', async () => {
    const { el } = await render();

    expect(el.querySelector('p-table')).not.toBeNull();
    const [first, second] = [...el.querySelectorAll('tbody tr')].map(
      (row) => row.textContent ?? '',
    );
    expect(first).toContain('#1045');
    expect(first).toContain('invoicing.status.Failed');
    expect(first).toContain('invoicing.unresolved.refusedBecause');
    expect(second).toContain('invoicing.status.Unissuable');
    expect(second).toContain('invoicing.unresolved.reason.currency');
  });

  it('says an order ikas closed in part is stuck for that, not for what PayFlex once said', async () => {
    const { el } = await render({ items: [PARTLY_REFUNDED, RECORDED_PARTLY_CLOSED] });

    const [refunded, recorded] = [...el.querySelectorAll('tbody tr')].map(
      (row) => row.textContent ?? '',
    );
    expect(refunded).toContain('invoicing.unresolved.reason.closedInPart');
    expect(refunded).not.toContain('invoicing.unresolved.refusedBecause');
    expect(recorded).toContain('invoicing.unresolved.reason.partlyClosed');
  });

  it('lists them as cards on a phone, and no table', async () => {
    const { el } = await render({ mobile: true });

    expect(el.querySelector('p-table')).toBeNull();
    const cards = [...el.querySelectorAll('li button')].map((card) => card.textContent ?? '');
    expect(cards).toHaveLength(2);
    expect(cards[0]).toContain('#1045');
  });

  it.each([false, true])('opens the tapped order (phone: %s)', async (mobile) => {
    const { el, opened } = await render({ mobile });

    const rows = el.querySelectorAll<HTMLElement>(mobile ? 'li button' : 'tbody tr');
    rows[1].click();

    expect(opened).toEqual(['o-1046']);
  });
});
