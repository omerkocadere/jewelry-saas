import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { PlatformFreezeListService } from '@core/api/platform-freeze-list/platform-freeze-list.service';
import type { FreezeListEntryDto, FreezeListOverviewDto } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { NEVER, of } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { FreezeListPage } from './freeze-list-page';

const OVERVIEW: FreezeListOverviewDto = {
  lastAttemptAt: '2026-10-12T09:30:00Z',
  lastConfirmedAt: '2026-10-12T09:30:00Z',
  consecutiveFailures: 0,
  lastError: null,
  lastRescannedVersionId: 2,
  versions: [
    {
      id: 2,
      fetchedAt: '2026-10-12T09:30:00Z',
      contentHash: 'abcdef0123456789',
      entryCount: 2302,
      unSecurityCouncilCount: 476,
      foreignRequestCount: 109,
      domesticCount: 1442,
      weaponsOfMassDestructionCount: 275,
    },
    {
      id: 1,
      fetchedAt: '2026-10-12T09:00:00Z',
      contentHash: '0123456789abcdef',
      entryCount: 2300,
      unSecurityCouncilCount: 476,
      foreignRequestCount: 109,
      domesticCount: 1440,
      weaponsOfMassDestructionCount: 275,
    },
  ],
};

const ENTRY: FreezeListEntryDto = {
  sourceNumber: 41,
  section: 'Domestic',
  fullName: 'AHMET ÖRNEK LİSTEDE',
  otherNames: null,
  identityText: '12345678901',
  nationality: null,
  birthDate: null,
  birthPlace: null,
  motherName: null,
  fatherName: null,
  organization: null,
  decision: null,
};

type SearchForm = FieldTree<{ term: string }>;

describe('FreezeListPage', () => {
  let searched: string[];

  beforeEach(() => {
    vi.useFakeTimers();
    searched = [];
  });

  afterEach(() => vi.useRealTimers());

  async function render({ loading = false } = {}) {
    TestBed.configureTestingModule({
      imports: [FreezeListPage],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        { provide: ToastHelper, useValue: { success: vi.fn() } },
        { provide: NavigationStore, useValue: { isMobile: signal(true) } },
        {
          provide: PlatformFreezeListService,
          useValue: {
            getFreezeListOverview: () => (loading ? NEVER : of(OVERVIEW)),
            searchFreezeList: ({ term }: { term: string }) => {
              searched.push(term);
              return of([ENTRY]);
            },
            refreshPlatformFreezeList: () => of(OVERVIEW),
          },
        },
      ],
    });

    const fixture = TestBed.createComponent(FreezeListPage);
    const settle = async (ms = 0) => {
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };
    fixture.detectChanges();
    await settle();

    const form = (fixture.componentInstance as unknown as { searchForm: SearchForm }).searchForm;
    return { host: fixture.nativeElement as HTMLElement, form, settle };
  }

  it('shows a skeleton while the overview is on its way', async () => {
    const { host } = await render({ loading: true });

    expect(host.querySelector('p-skeleton')).not.toBeNull();
  });

  it('shows the counts of the current version', async () => {
    const { host } = await render();

    const text = host.textContent!;
    // The grouping separator is the locale's, so the figure is matched without it.
    expect(text).toMatch(/1[.,]442/);
    expect(text).toContain('476');
    expect(text).toContain('109');
    expect(text).toContain('275');
  });

  it('searches only from two letters on', async () => {
    const { form, settle } = await render();

    form.term().value.set('a');
    await settle(600);
    expect(searched).toEqual([]);

    form.term().value.set('ah');
    await settle(600);
    expect(searched).toEqual(['ah']);
  });
});
