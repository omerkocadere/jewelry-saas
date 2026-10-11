import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  CurrentAccountEntryDto,
  ExportStatementParams,
  GetEntriesParams,
  PaginatedListOfCurrentAccountEntryDto,
  SettlementUnit,
} from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { FileDownloadHelper } from '@core/ui';
import { MessageService } from 'primeng/api';
import { providePrimeNG } from 'primeng/config';
import { of, throwError, type Observable } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { CounterpartyEntries } from './counterparty-entries';

/** A collection typed at the counter: no fiş behind it, so no invoice chip and no link. */
const entry = (over: Partial<CurrentAccountEntryDto> = {}): CurrentAccountEntryDto => ({
  id: 9,
  number: 'T14',
  occurredAt: '2026-10-05T09:30:00Z',
  unit: 'USD',
  amount: -300,
  balanceAfter: 900,
  entryType: 'Collection',
  sourceKind: 'Manual',
  sourceId: null,
  description: null,
  actorFullName: 'Ayşe Demir',
  vaultId: 7,
  vaultName: 'Kasa 1',
  invoice: null,
  ...over,
});

const pageOf = (items: CurrentAccountEntryDto[]): PaginatedListOfCurrentAccountEntryDto => ({
  pageNumber: 1,
  pageSize: 10,
  totalPages: 1,
  totalCount: items.length,
  hasPreviousPage: false,
  hasNextPage: false,
  items,
});

/** The screen's own seams, reached the way its template reaches them. */
interface LedgerSeams {
  filterForm: {
    unit: () => { value: { set(v: SettlementUnit | null): void } };
    from: () => { value: { set(v: Date | null): void } };
    to: () => { value: { set(v: Date | null): void } };
  };
  entries: { reset(): void; activeFilterCount(): number };
}

describe('CounterpartyEntries', () => {
  let asked: { counterpartyId: number; params: GetEntriesParams }[];
  let answer: () => Observable<PaginatedListOfCurrentAccountEntryDto>;
  /** Every statement asked for: whose, and with what. */
  let statements: { counterpartyId: number; params: ExportStatementParams }[];
  /** The names the downloaded statements were saved under. */
  let saved: string[];

  beforeEach(() => {
    vi.useFakeTimers();
    asked = [];
    statements = [];
    saved = [];
    answer = () => of(pageOf([entry()]));
  });

  afterEach(() => vi.useRealTimers());

  async function render() {
    TestBed.configureTestingModule({
      imports: [CounterpartyEntries],
      providers: [
        providePrimeNG({}),
        provideRouter([]),
        provideTranslocoTesting(),
        // The statement's button reports a refused export through the app's toasts.
        MessageService,
        {
          provide: CurrentAccountsService,
          useValue: {
            getEntries: (counterpartyId: number, params: GetEntriesParams) => {
              asked.push({ counterpartyId, params });
              return answer();
            },
            exportStatement: (counterpartyId: number, params: ExportStatementParams) => {
              statements.push({ counterpartyId, params });
              return of(new Blob());
            },
          },
        },
        // The file never reaches a disk here: only the name it would be saved under is kept.
        {
          provide: FileDownloadHelper,
          useValue: { saveAs: (_: Blob, name: string) => saved.push(name) },
        },
        { provide: NavigationStore, useValue: { isMobile: signal(false) } },
      ],
    });

    const fixture = TestBed.createComponent(CounterpartyEntries);
    fixture.componentRef.setInput('counterpartyId', 42);

    const flush = async (ms = 0) => {
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };

    fixture.detectChanges();
    await flush();

    const el = fixture.nativeElement as HTMLElement;

    return {
      screen: fixture.componentInstance as unknown as LedgerSeams,
      fixture,
      el,
      flush,
      /** Past the filters' debounce. */
      settle: () => flush(600),
      openCard: (id: number) => fixture.componentRef.setInput('counterpartyId', id),
      statementButton: () => el.querySelector<HTMLButtonElement>('app-export-button button')!,
    };
  }

  it('asks for the first page of the card’s whole history, every register in it', async () => {
    await render();

    expect(asked).toHaveLength(1);
    expect(asked[0].counterpartyId).toBe(42);
    expect(asked[0].params).toMatchObject({ PageNumber: 1, PageSize: 10 });
    expect(asked[0].params.Unit).toBeUndefined();
    expect(asked[0].params.From).toBeUndefined();
    expect(asked[0].params.To).toBeUndefined();
  });

  it('narrows by the register and the period, each end the day that was picked', async () => {
    const { screen, settle } = await render();

    screen.filterForm.unit().value.set('USD');
    screen.filterForm.from().value.set(new Date(2026, 9, 1));
    screen.filterForm.to().value.set(new Date(2026, 9, 31));
    await settle();

    // Three boxes, one question.
    expect(asked).toHaveLength(2);
    expect(asked[1].params).toMatchObject({
      PageNumber: 1,
      Unit: 'USD',
      From: '2026-10-01',
      To: '2026-10-31',
    });
  });

  it('counts its filters on the panel, and "clear" puts all three back', async () => {
    const { screen, el, settle, flush } = await render();

    screen.filterForm.unit().value.set('PureGoldGram');
    screen.filterForm.from().value.set(new Date(2026, 9, 1));
    await settle();
    expect(screen.entries.activeFilterCount()).toBe(2);
    expect(el.querySelector('app-filter-panel p-badge')?.textContent?.trim()).toBe('2');

    screen.entries.reset();
    await flush();

    expect(screen.entries.activeFilterCount()).toBe(0);
    expect(asked.at(-1)?.params.Unit).toBeUndefined();
    expect(asked.at(-1)?.params.From).toBeUndefined();
  });

  it('reads itself again from the first page when the card has posted a movement, filters kept', async () => {
    const { screen, settle, flush, el, fixture } = await render();

    screen.filterForm.unit().value.set('TRY');
    await settle();
    answer = () => of(pageOf([entry({ id: 10, number: 'T15', unit: 'TRY' })]));

    fixture.componentInstance.reload();
    await flush();

    expect(asked).toHaveLength(3);
    expect(asked[2].params).toMatchObject({ PageNumber: 1, Unit: 'TRY' });
    expect(el.querySelector('tbody')?.textContent).toContain('T15');
  });

  it('reads another card’s ledger at once, without waiting out the filters’ pause', async () => {
    const { openCard, flush } = await render();

    openCard(43);
    await flush();

    expect(asked.map((request) => request.counterpartyId)).toEqual([42, 43]);
    expect(asked[1].params).toMatchObject({ PageNumber: 1 });
  });

  it('keeps the statement waiting for a register, and says what it is waiting for', async () => {
    const { screen, el, flush, statementButton } = await render();

    expect(statementButton().disabled).toBe(true);
    expect(el.textContent).toContain('currentAccount.exportPickUnit');

    // The button follows the box, not the list: it is pressable before the list has been asked again.
    screen.filterForm.unit().value.set('USD');
    await flush();

    expect(statementButton().disabled).toBe(false);
    expect(el.textContent).not.toContain('currentAccount.exportPickUnit');
  });

  /**
   * The statement is asked with the days that were picked and no others. An end left open is the
   * server's to resolve — the account's first movement, its last — and a day made up here to fill
   * it was once printed on the customer's paper as the date of the devir row.
   */
  describe('the statement', () => {
    // Midday, so "today" is the same calendar day in whatever zone the suite runs.
    beforeEach(() => vi.setSystemTime(new Date(2026, 9, 11, 12)));

    it('is asked for the register and both days, when both were picked', async () => {
      const { screen, flush, statementButton } = await render();

      screen.filterForm.unit().value.set('PureGoldGram');
      screen.filterForm.from().value.set(new Date(2026, 9, 1));
      screen.filterForm.to().value.set(new Date(2026, 9, 31));
      await flush();
      statementButton().click();
      await flush();

      expect(statements).toEqual([
        {
          counterpartyId: 42,
          params: { Unit: 'PureGoldGram', From: '2026-10-01', To: '2026-10-31' },
        },
      ]);
      expect(saved).toEqual(['export.filePrefix.statement-2026-10-01_2026-10-31.xlsx']);
    });

    it('is asked with the one day that was picked, and no other end made up beside it', async () => {
      const { screen, flush, statementButton } = await render();

      screen.filterForm.unit().value.set('USD');
      screen.filterForm.from().value.set(new Date(2026, 9, 1));
      await flush();
      statementButton().click();
      await flush();

      screen.filterForm.from().value.set(null);
      screen.filterForm.to().value.set(new Date(2026, 9, 31));
      await flush();
      statementButton().click();
      await flush();

      expect(statements.map((statement) => statement.params)).toEqual([
        { Unit: 'USD', From: '2026-10-01', To: undefined },
        { Unit: 'USD', From: undefined, To: '2026-10-31' },
      ]);
    });

    it('is asked with no day at all for the whole history — the file is named for the day it was taken', async () => {
      const { screen, flush, statementButton } = await render();

      screen.filterForm.unit().value.set('TRY');
      await flush();
      statementButton().click();
      await flush();

      expect(statements).toEqual([
        { counterpartyId: 42, params: { Unit: 'TRY', From: undefined, To: undefined } },
      ]);
      expect(saved).toEqual(['export.filePrefix.statement-2026-10-11.xlsx']);
    });
  });

  it('draws a ledger that could not be read as that, with its retry', async () => {
    answer = () => throwError(() => new Error('offline'));
    const { el, flush } = await render();

    expect(el.querySelector('app-load-error')).not.toBeNull();

    answer = () => of(pageOf([entry()]));
    el.querySelector<HTMLButtonElement>('app-load-error button')!.click();
    await flush();

    expect(el.querySelector('app-load-error')).toBeNull();
    expect(el.querySelector('tbody')?.textContent).toContain('T14');
  });
});
