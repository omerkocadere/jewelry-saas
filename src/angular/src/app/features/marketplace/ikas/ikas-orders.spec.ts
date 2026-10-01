import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import type { GetIkasOrdersParams, IkasConnectionDto, UserProfileDto } from '@core/api/models';
import { AppRoles } from '@core/constants';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { IkasOrders } from './ikas-orders';

const CONNECTED: IkasConnectionDto = {
  isConnected: true,
  clientIdHint: '5ce015a2…',
  verifiedAt: '2026-09-30T22:42:31Z',
  requiresReconnect: false,
};

const NO_ORDERS = {
  pageNumber: 1,
  pageSize: 20,
  totalPages: 0,
  totalCount: 0,
  hasPreviousPage: false,
  hasNextPage: false,
  items: [],
};

/** The form the page edits, as the test drives it. */
interface Filters {
  preset(): { value: { set(v: string): void } };
  from(): { value: { set(v: Date | null): void } };
  to(): { value: { set(v: Date | null): void } };
  packageStatus(): { value: { set(v: string | null): void } };
  search(): { value: { set(v: string): void } };
}

/**
 * The orders list asks ikas as the filters change, the way every other list here does — debounced, so
 * a typed order number is one question, not one per keystroke, and never with half a date range.
 */
describe('IkasOrders', () => {
  let asked: GetIkasOrdersParams[];

  beforeEach(() => {
    vi.useFakeTimers();
    // A Thursday, mid-morning, in the shop's calendar.
    vi.setSystemTime(new Date(2026, 9, 1, 10, 0));
    asked = [];

    TestBed.configureTestingModule({
      imports: [IkasOrders],
      providers: [
        providePrimeNG({}),
        provideRouter([]),
        provideTranslocoTesting(),
        {
          provide: MarketplaceIkasService,
          useValue: {
            getIkasConnection: () => of(CONNECTED),
            getIkasOrders: (params: GetIkasOrdersParams) => {
              asked.push(params);
              return of(NO_ORDERS);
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
    const settle = async () => {
      await vi.advanceTimersByTimeAsync(600);
      fixture.detectChanges();
    };
    return { fixture, filters, settle };
  }

  it('opens on the last three days, asked once', async () => {
    await render();

    expect(asked).toHaveLength(1);
    expect(asked[0]).toMatchObject({ From: '2026-09-29', To: '2026-10-01', PageNumber: 1 });
  });

  it('asks again as soon as a period or a parcel state is picked', async () => {
    const { filters, settle } = await render();

    filters.preset().value.set('today');
    await settle();
    filters.packageStatus().value.set('DELIVERED');
    await settle();

    expect(asked.slice(1)).toEqual([
      expect.objectContaining({ From: '2026-10-01', To: '2026-10-01' }),
      expect.objectContaining({ From: '2026-10-01', To: '2026-10-01', PackageStatus: 'DELIVERED' }),
    ]);
  });

  it('asks once for a typed order number, not once per key', async () => {
    const { filters, settle } = await render();

    for (const typed of ['3', '39', '394', '3940']) {
      filters.search().value.set(typed);
      await vi.advanceTimersByTimeAsync(100);
    }
    await settle();

    expect(asked.slice(1)).toEqual([expect.objectContaining({ SearchTerm: '3940' })]);
  });

  it('waits for both ends of a hand-picked range, and keeps the list it has meanwhile', async () => {
    const { filters, settle } = await render();

    filters.preset().value.set('custom');
    await settle();
    filters.from().value.set(new Date(2026, 8, 20));
    await settle();
    expect(asked).toHaveLength(1);

    filters.to().value.set(new Date(2026, 8, 25));
    await settle();
    expect(asked.slice(1)).toEqual([
      expect.objectContaining({ From: '2026-09-20', To: '2026-09-25' }),
    ]);
  });

  it('asks again, once, on refresh — and for today, should the page have stayed open past midnight', async () => {
    const { fixture, settle } = await render();

    vi.setSystemTime(new Date(2026, 9, 2, 0, 30));
    (fixture.componentInstance as unknown as { refresh(): void }).refresh();
    await settle();

    expect(asked.slice(1)).toEqual([
      expect.objectContaining({ From: '2026-09-30', To: '2026-10-02' }),
    ]);
  });
});
