import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ComplianceService } from '@core/api/compliance/compliance.service';
import type {
  FreezeListMatchListItemDto,
  FreezeListStateDto,
  GetFreezeListMatchesParams,
  PaginatedListOfFreezeListMatchListItemDto,
} from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ReviewList } from './review-list';

const row = (over: Partial<FreezeListMatchListItemDto>): FreezeListMatchListItemDto => ({
  id: 1,
  counterpartyId: 5,
  counterpartyName: 'Ahmet Örnek',
  kind: 'Number',
  entrySection: 'Domestic',
  status: 'Pending',
  firstSeenAt: '2026-10-12T09:00:00Z',
  decidedAt: null,
  ...over,
});

const pageOf = (
  items: FreezeListMatchListItemDto[],
): PaginatedListOfFreezeListMatchListItemDto => ({
  pageNumber: 1,
  pageSize: 10,
  totalPages: 1,
  totalCount: items.length,
  hasPreviousPage: false,
  hasNextPage: false,
  items,
});

const CONFIRMED: FreezeListStateDto = {
  lastConfirmedAt: '2026-10-12T09:30:00Z',
  unavailable: false,
};

describe('ReviewList', () => {
  let asked: GetFreezeListMatchesParams[];
  let state: FreezeListStateDto;
  let refreshFreezeList: ReturnType<typeof vi.fn>;
  let warn: ReturnType<typeof vi.fn>;
  let failToLoad: boolean;
  let extraRows: FreezeListMatchListItemDto[];

  beforeEach(() => {
    vi.useFakeTimers();
    asked = [];
    state = CONFIRMED;
    refreshFreezeList = vi.fn(() => of(CONFIRMED));
    warn = vi.fn();
    failToLoad = false;
    extraRows = [];
  });

  afterEach(() => vi.useRealTimers());

  async function render() {
    TestBed.configureTestingModule({
      imports: [ReviewList],
      providers: [
        providePrimeNG({}),
        provideRouter([]),
        provideTranslocoTesting(),
        { provide: ToastHelper, useValue: { success: vi.fn(), warn } },
        {
          provide: ComplianceService,
          useValue: {
            getFreezeListMatches: (params: GetFreezeListMatchesParams) => {
              asked.push(params);
              if (failToLoad) return throwError(() => new Error('down'));
              return of(
                pageOf([
                  row({ id: 3, counterpartyName: 'Ahmet Örnek' }),
                  row({ id: 2, counterpartyName: 'Veli Kaya', status: 'Confirmed' }),
                  ...extraRows,
                ]),
              );
            },
            getFreezeListState: () => of(state),
            refreshFreezeList,
          },
        },
        // The phone: a card per review, which is the layout this screen is written for first.
        { provide: NavigationStore, useValue: { isMobile: signal(true) } },
      ],
    });

    const fixture = TestBed.createComponent(ReviewList);
    const settle = async () => {
      await vi.advanceTimersByTimeAsync(600);
      fixture.detectChanges();
    };
    fixture.detectChanges();
    await settle();

    return { fixture, settle, host: fixture.nativeElement as HTMLElement };
  }

  it('asks for the waiting reviews first, and links each to its own page', async () => {
    const { host } = await render();

    expect(asked[0].Status).toBe('Pending');
    const links = [...host.querySelectorAll<HTMLAnchorElement>('a[href^="/admin/compliance/"]')];
    expect(links.map((link) => link.getAttribute('href'))).toEqual([
      '/admin/compliance/3',
      '/admin/compliance/2',
    ]);
    expect(links[0].textContent).toContain('Ahmet Örnek');
  });

  it('draws a review that no longer applies in its own words, as a plain record', async () => {
    extraRows = [row({ id: 1, counterpartyName: 'Ayşe Demir', status: 'Superseded' })];

    const { host } = await render();

    expect(host.textContent).toContain('compliance.status.Superseded');
  });

  it('says when the list could not be confirmed', async () => {
    state = { lastConfirmedAt: '2026-10-12T08:00:00Z', unavailable: true };

    const { host } = await render();

    expect(host.textContent).toContain('compliance.listUnavailable');
  });

  it('refreshes the list on demand', async () => {
    const { host, settle } = await render();

    host.querySelector<HTMLButtonElement>('button[aria-label="compliance.refreshList"]')!.click();
    await settle();

    expect(refreshFreezeList).toHaveBeenCalledOnce();
  });

  it('says so when the refresh could not reach MASAK', async () => {
    refreshFreezeList.mockReturnValue(
      of({ lastConfirmedAt: '2026-10-12T08:00:00Z', unavailable: true }),
    );
    const { host, settle } = await render();

    host.querySelector<HTMLButtonElement>('button[aria-label="compliance.refreshList"]')!.click();
    await settle();

    expect(warn).toHaveBeenCalledOnce();
  });

  it('never calls a list that failed to load empty', async () => {
    failToLoad = true;

    const { host } = await render();

    expect(host.textContent).toContain('compliance.loadError');
    expect(host.textContent).not.toContain('compliance.empty');
    expect(host.textContent).not.toContain('compliance.allShown');
  });
});
