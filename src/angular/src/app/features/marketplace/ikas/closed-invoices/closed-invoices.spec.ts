import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type { ClosedOrderInvoiceDto, GetClosedOrderInvoicesParams } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ClosedInvoices } from './closed-invoices';

const REFUNDED: ClosedOrderInvoiceDto = {
  id: 21,
  orderId: 'o-1045',
  orderNumber: '1045',
  status: 'Issued',
  invoiceNumber: 'KGA2026000000001',
  closure: 'Refunded',
  noticedAt: '2026-09-30T08:15:00Z',
  total: 1550,
};

const PART_REFUNDED: ClosedOrderInvoiceDto = {
  ...REFUNDED,
  id: 22,
  orderId: 'o-1046',
  orderNumber: '1046',
  invoiceNumber: 'KGA2026000000002',
  closure: 'PartiallyRefunded',
};

/** The form the tab edits, as the test drives it. */
type Field<T> = () => { value: { set(v: T): void } };
interface Filters {
  period: { preset: Field<string> };
  kind: Field<string | null>;
  search: Field<string>;
}

/**
 * "İptal / İade" — the invoiced orders ikas cancelled or refunded, in the orders tab's shape: a filter
 * panel (kind, period, order number), a table on a desk, cards on a phone, and "Hallettim" on each row.
 */
describe('ClosedInvoices', () => {
  let asked: GetClosedOrderInvoicesParams[];
  let handled: string[];

  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date(2026, 9, 1, 10, 0));
    asked = [];
    handled = [];
  });

  afterEach(() => vi.useRealTimers());

  async function render({ mobile = false } = {}) {
    TestBed.configureTestingModule({
      imports: [ClosedInvoices],
      providers: [
        providePrimeNG({}),
        // The one label a row's number goes into, spelled out: telling the rows apart is what is under test.
        provideTranslocoTesting({ 'invoicing.closure.handleOrder': 'handle #{{number}}' }),
        { provide: NavigationStore, useValue: { isMobile: signal(mobile) } },
        {
          provide: MarketplaceInvoicingService,
          useValue: {
            getClosedOrderInvoices: (params: GetClosedOrderInvoicesParams) => {
              asked.push(params);
              return of({
                pageNumber: 1,
                pageSize: 25,
                totalPages: 1,
                totalCount: 2,
                hasPreviousPage: false,
                hasNextPage: false,
                items: [REFUNDED, PART_REFUNDED],
              });
            },
          },
        },
        {
          provide: MarketplaceIkasService,
          useValue: {
            handleIkasOrderClosure: (orderId: string) => {
              handled.push(orderId);
              return of({});
            },
          },
        },
      ],
    });

    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
    const fixture = TestBed.createComponent(ClosedInvoices);
    const opened: string[] = [];
    const told: string[] = [];
    fixture.componentInstance.opened.subscribe((id) => opened.push(id));
    fixture.componentInstance.handled.subscribe((id) => told.push(id));
    const flush = async (ms = 0) => {
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };
    fixture.detectChanges();
    await flush();

    const filters = (fixture.componentInstance as unknown as { filterForm: Filters }).filterForm;
    const el = fixture.nativeElement as HTMLElement;
    const clear = async () => {
      (el.querySelector('[aria-label="common.clearFilters"]') as HTMLElement).click();
      await flush(600);
    };
    return { filters, el, opened, told, flush, settle: () => flush(600), clear };
  }

  it('opens on every closure still to answer for: no period, no kind, no number', async () => {
    await render();

    expect(asked).toHaveLength(1);
    expect(asked[0]).toMatchObject({ PageNumber: 1 });
    expect(asked[0].Closure).toBeUndefined();
    expect(asked[0].From).toBeUndefined();
    expect(asked[0].Search).toBeUndefined();
  });

  it('sends a picked kind, a period and a number, and clear drops the kind and the number', async () => {
    const { filters, flush, settle, clear } = await render();

    filters.period.preset().value.set('week');
    await flush();
    expect(asked.at(-1)).toMatchObject({ From: '2026-09-28', To: '2026-10-04' });

    filters.kind().value.set('PartiallyCancelled');
    filters.search().value.set('10');
    await settle();
    expect(asked.at(-1)).toMatchObject({
      Closure: 'PartiallyCancelled',
      Search: '10',
      From: '2026-09-28',
    });

    // The period is the list's tab, not a filter: clear leaves it.
    await clear();
    expect(asked.at(-1)!.Closure).toBeUndefined();
    expect(asked.at(-1)!.Search).toBeUndefined();
    expect(asked.at(-1)).toMatchObject({ From: '2026-09-28' });
  });

  it('names each closure on a desk — a partial one as partial — with the invoice it left standing', async () => {
    const { el } = await render();

    expect(el.querySelector('p-table')).not.toBeNull();
    const [first, second] = [...el.querySelectorAll('tbody tr')].map(
      (row) => row.textContent ?? '',
    );
    expect(first).toContain('#1045');
    expect(first).toContain('KGA2026000000001');
    expect(first).toContain('invoicing.closure.Refunded');
    expect(second).toContain('invoicing.closure.PartiallyRefunded');
  });

  it('lists them as cards on a phone, and no table', async () => {
    const { el } = await render({ mobile: true });

    expect(el.querySelector('p-table')).toBeNull();
    const cards = [...el.querySelectorAll('li')].map((card) => card.textContent ?? '');
    expect(cards).toHaveLength(2);
    expect(cards[1]).toContain('invoicing.closure.PartiallyRefunded');
  });

  it.each([false, true])('opens the tapped order (phone: %s)', async (mobile) => {
    const { el, opened } = await render({ mobile });

    const rows = el.querySelectorAll<HTMLElement>(mobile ? 'li [data-open]' : 'tbody tr');
    rows[0].click();

    expect(opened).toEqual(['o-1045']);
  });

  it.each([false, true])(
    '"Hallettim" answers for the row, asks the list again and says so — without opening it (phone: %s)',
    async (mobile) => {
      const { el, opened, told, flush } = await render({ mobile });
      const before = asked.length;

      const buttons = [...el.querySelectorAll<HTMLElement>('button')].filter((b) =>
        b.textContent?.includes('invoicing.closure.handle'),
      );
      expect(buttons).toHaveLength(2);
      buttons[1].click();
      await flush();

      expect(handled).toEqual(['o-1046']);
      expect(asked.length).toBe(before + 1);
      expect(told).toEqual(['o-1046']);
      expect(opened).toEqual([]);
    },
  );

  it.each([false, true])(
    'names each "Hallettim" for its order, so a screen reader tells them apart (phone: %s)',
    async (mobile) => {
      const { el } = await render({ mobile });

      const names = [...el.querySelectorAll<HTMLElement>('button')]
        .filter((b) => b.textContent?.includes('invoicing.closure.handle'))
        .map((b) => b.getAttribute('aria-label'));

      expect(names).toEqual(['handle #1045', 'handle #1046']);
    },
  );
});
