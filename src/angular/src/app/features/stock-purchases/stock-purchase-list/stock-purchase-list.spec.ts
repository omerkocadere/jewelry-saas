import { signal, type Signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type {
  CounterpartyOptionDto,
  GetStockPurchasesParams,
  PaginatedListOfStockPurchaseListItemDto,
  StockPurchaseListItemDto,
} from '@core/api/models';
import { StockPurchasesService } from '@core/api/stock-purchases/stock-purchases.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { MessageService } from 'primeng/api';
import { providePrimeNG } from 'primeng/config';
import { of, throwError, type Observable } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { StockPurchaseList } from './stock-purchase-list';

const purchase = (over: Partial<StockPurchaseListItemDto> = {}): StockPurchaseListItemDto => ({
  id: 418,
  number: 'A418',
  status: 'Completed',
  occurredAt: '2026-10-05T09:30:00Z',
  counterpartyId: 42,
  counterpartyName: 'Usta Atölye',
  vaultId: 7,
  vaultName: 'Mal Kasası',
  grams: 1200,
  fineGrams: 702,
  debts: [
    { unit: 'PureGoldGram', amount: 702 },
    { unit: 'USD', amount: 3600 },
  ],
  recordedByFullName: 'Ayşe Demir',
  ...over,
});

const pageOf = (items: StockPurchaseListItemDto[]): PaginatedListOfStockPurchaseListItemDto => ({
  pageNumber: 1,
  pageSize: 10,
  totalPages: 1,
  totalCount: items.length,
  hasPreviousPage: false,
  hasNextPage: false,
  items,
});

const WORKSHOP: CounterpartyOptionDto = {
  id: 42,
  fullName: 'Usta Atölye',
  role: 'Workshop',
  phoneNumber: null,
  balances: [],
};

/** The screen's own seams, reached the way its template reaches them. */
interface ListSeams {
  filterForm: {
    status: () => { value: { set(v: string | null): void } };
    from: () => { value: { set(v: Date | null): void } };
    to: () => { value: { set(v: Date | null): void } };
  };
  supplier: { entity: Signal<CounterpartyOptionDto | null>; pick(c: CounterpartyOptionDto | null): void };
  table: { reset(): void };
}

describe('StockPurchaseList', () => {
  let asked: GetStockPurchasesParams[];
  let answer: () => Observable<PaginatedListOfStockPurchaseListItemDto>;

  beforeEach(() => {
    vi.useFakeTimers();
    asked = [];
    answer = () =>
      of(pageOf([purchase(), purchase({ id: 417, number: 'A417', status: 'Cancelled' })]));
  });

  afterEach(() => vi.useRealTimers());

  async function render({ mobile = false } = {}) {
    TestBed.configureTestingModule({
      imports: [StockPurchaseList],
      providers: [
        providePrimeNG({}),
        provideRouter([]),
        provideTranslocoTesting(),
        // The page hosts the new-purchase dialog, whose save reports through the app's toasts.
        MessageService,
        {
          provide: StockPurchasesService,
          useValue: {
            getStockPurchases: (params: GetStockPurchasesParams) => {
              asked.push(params);
              return answer();
            },
          },
        },
        { provide: VaultsService, useValue: { getMyVaults: () => of([]) } },
        { provide: CounterpartiesService, useValue: { searchCounterparties: () => of([]) } },
        { provide: NavigationStore, useValue: { isMobile: signal(mobile) } },
      ],
    });

    const fixture = TestBed.createComponent(StockPurchaseList);
    const flush = async (ms = 0) => {
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };

    fixture.detectChanges();
    await flush();

    return {
      screen: fixture.componentInstance as unknown as ListSeams,
      el: fixture.nativeElement as HTMLElement,
      flush,
      /** Past the filters' debounce. */
      settle: () => flush(600),
    };
  }

  it('asks for the first page with no filter set, cancelled purchases included', async () => {
    await render();

    expect(asked).toHaveLength(1);
    expect(asked[0]).toMatchObject({ PageNumber: 1 });
    expect(asked[0].Status).toBeUndefined();
    expect(asked[0].CounterpartyId).toBeUndefined();
    expect(asked[0].From).toBeUndefined();
    expect(asked[0].To).toBeUndefined();
  });

  it('lists a purchase on a desk: its number, its supplier, a chip per debt, and who recorded it', async () => {
    const { el } = await render();
    const [first, second] = [...el.querySelectorAll('tbody tr')].map(
      (row) => row.textContent ?? '',
    );

    expect(first).toContain('A418');
    expect(first).toContain('Usta Atölye');
    expect(first).toContain('Mal Kasası');
    expect(first).toContain('702.00 gr');
    expect(first).toContain('$3,600.00');
    expect(first).toContain('Ayşe Demir');
    expect(first).not.toContain('stockPurchase.status.Cancelled');
    // The cancelled one is still on the list, and says so.
    expect(second).toContain('A417');
    expect(second).toContain('stockPurchase.status.Cancelled');
  });

  it('lists the same purchases on a phone as links to their own pages', async () => {
    const { el } = await render({ mobile: true });
    const rows = [...el.querySelectorAll<HTMLAnchorElement>('ul a')];

    expect(rows.map((row) => row.getAttribute('href'))).toEqual([
      '/stock-purchases/418',
      '/stock-purchases/417',
    ]);
    expect(rows[0].textContent).toContain('Usta Atölye');
    expect(rows[0].textContent).toContain('702.00 gr');
    expect(rows[0].textContent).toContain('$3,600.00');
    expect(rows[1].textContent).toContain('stockPurchase.status.Cancelled');
    expect(el.querySelector('table')).toBeNull();
  });

  it('narrows to the supplier that was picked, and to a status', async () => {
    const { screen, settle } = await render();

    screen.supplier.pick(WORKSHOP);
    screen.filterForm.status().value.set('Cancelled');
    await settle();

    expect(asked.at(-1)).toMatchObject({ CounterpartyId: 42, Status: 'Cancelled', PageNumber: 1 });
  });

  it('sends the days that were picked, not the instants behind them', async () => {
    const { screen, settle } = await render();

    // Local midnight, as the date picker hands a day back.
    screen.filterForm.from().value.set(new Date(2026, 9, 1));
    screen.filterForm.to().value.set(new Date(2026, 9, 5));
    await settle();

    expect(asked.at(-1)).toMatchObject({ From: '2026-10-01', To: '2026-10-05' });
  });

  it('drops the picked card with the rest when the filters are cleared', async () => {
    const { screen, settle } = await render();

    screen.supplier.pick(WORKSHOP);
    await settle();
    expect(screen.supplier.entity()).toEqual(WORKSHOP);

    screen.table.reset();
    await settle();

    expect(screen.supplier.entity()).toBeNull();
    expect(asked.at(-1)?.CounterpartyId).toBeUndefined();
  });

  it('says so when there is nothing to list', async () => {
    answer = () => of(pageOf([]));
    const { el } = await render({ mobile: true });

    expect(el.textContent).toContain('stockPurchase.empty');
    // "All shown" under "nothing to show" would say it twice.
    expect(el.textContent).not.toContain('stockPurchase.allShown');
  });

  it('offers a retry, and no empty list, when the purchases cannot be read', async () => {
    answer = () => throwError(() => new Error('down'));
    const { el, flush } = await render({ mobile: true });

    expect(el.textContent).toContain('stockPurchase.loadError');
    expect(el.textContent).not.toContain('stockPurchase.empty');

    answer = () => of(pageOf([purchase()]));
    el.querySelector<HTMLButtonElement>('p-message button')!.click();
    await flush();

    expect(asked).toHaveLength(2);
    expect(el.textContent).toContain('A418');
  });
});
