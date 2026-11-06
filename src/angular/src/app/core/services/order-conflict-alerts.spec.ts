import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { GetTrackedOrdersParams } from '@core/api/models';
import type { TenantModule } from '@core/constants';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { SessionStore } from '@core/state';
import { of, Subject, throwError } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderArrivals } from './order-arrivals';
import { OrderConflictAlerts } from './order-conflict-alerts';

/**
 * `answers` are what the ikas conflicts count says one ask after another, `dhlAnswers` the DHL conflicts': the two are two
 * questions of the list, asked apart, so each has its own.
 */
function setUp(
  options: { modules?: TenantModule[]; answers?: (number | Error)[]; dhlAnswers?: (number | Error)[] } = {},
) {
  const answers = { ikas: [...(options.answers ?? [2])], dhl: [...(options.dhlAnswers ?? [0])] };
  const asked: GetTrackedOrdersParams[] = [];
  const arrived$ = new Subject<unknown>();
  const changed$ = new Subject<void>();
  const resynced$ = new Subject<void>();
  const modules = signal<TenantModule[]>(options.modules ?? ['OrderTracking']);
  TestBed.configureTestingModule({
    providers: [
      {
        provide: OrderTrackingService,
        useValue: {
          getTrackedOrders: (params: GetTrackedOrdersParams) => {
            asked.push(params);
            const queue = params.DhlConflictsOnly ? answers.dhl : answers.ikas;
            const answer = queue.length > 1 ? queue.shift()! : queue[0]!;
            return answer instanceof Error
              ? throwError(() => answer)
              : of({ items: [], totalCount: answer });
          },
        },
      },
      {
        provide: SessionStore,
        useValue: {
          hasTenantRole: signal(true),
          canUseModule: (module: TenantModule) => modules().includes(module),
        },
      },
      { provide: OrderArrivals, useValue: { arrived$, changed$, resynced$ } },
    ],
  });
  const alerts = TestBed.inject(OrderConflictAlerts);
  const settled = async (count: number, dhlCount?: number) =>
    vi.waitFor(() => {
      TestBed.tick();
      expect(alerts.count()).toBe(count);
      if (dhlCount !== undefined) expect(alerts.dhlCount()).toBe(dhlCount);
    });
  const asks = (question: 'ConflictsOnly' | 'DhlConflictsOnly') =>
    asked.filter((params) => params[question]).length;
  return { alerts, asked, asks, arrived$, changed$, resynced$, modules, settled };
}

describe('OrderConflictAlerts', () => {
  // Two lists, two numbers: the web orders ikas has not closed — "Çakışmalar" — and the cancelled orders that still hold a
  // parcel of DHL's — "DHL çakışmaları". Each is its own list's number, so neither hides in the other.
  it('counts the orders in conflict with ikas and those DHL still holds a parcel of, apart, and reads no rows', async () => {
    const { alerts, asked, settled } = setUp({ answers: [2], dhlAnswers: [5] });

    await settled(2, 5);

    expect(alerts.count()).toBe(2);
    expect(alerts.dhlCount()).toBe(5);
    expect(asked).toHaveLength(2);
    expect(asked).toContainEqual({ ConflictsOnly: true, PageNumber: 1, PageSize: 1 });
    expect(asked).toContainEqual({ DhlConflictsOnly: true, PageNumber: 1, PageSize: 1 });
  });

  // A plan without the order panel has no such list, and its endpoint answers 403: nothing is asked.
  it('asks nothing for a tenant without the order panel', async () => {
    const { alerts, asked } = setUp({ modules: ['Core'] });

    TestBed.tick();
    await Promise.resolve();

    expect(asked).toEqual([]);
    expect(alerts.count()).toBe(0);
    expect(alerts.dhlCount()).toBe(0);
  });

  // The sync is what tells the panel ikas shipped an order the tenant cancelled: an arrival or a change may make one,
  // and the stream coming back may have missed either.
  it('counts again when an order arrives, when one changes and when the stream comes back', async () => {
    vi.useFakeTimers();
    try {
      const { asks, arrived$, changed$, resynced$, settled } = setUp({ answers: [1, 2, 3, 4] });
      await settled(1);

      arrived$.next({});
      arrived$.next({});
      await vi.advanceTimersByTimeAsync(1_000);
      await settled(2);

      changed$.next();
      await vi.advanceTimersByTimeAsync(1_000);
      await settled(3);

      resynced$.next();
      await vi.advanceTimersByTimeAsync(1_000);
      await settled(4);

      // An import's burst is one count of each list, not one per order.
      expect(asks('ConflictsOnly')).toBe(4);
      expect(asks('DhlConflictsOnly')).toBe(4);
    } finally {
      vi.useRealTimers();
    }
  });

  // A cancel, a reopen or an untie made in this tab moves both numbers.
  it('counts both lists again on a refresh', async () => {
    const { alerts, settled } = setUp({ answers: [2, 1], dhlAnswers: [4, 3] });
    await settled(2, 4);

    alerts.refresh();

    await settled(1, 3);
  });

  // A failed re-count — a restarting backend — keeps the last number rather than dropping the warning.
  it('keeps the last count through a failed re-count', async () => {
    const { alerts, settled } = setUp({ answers: [2, new Error('502')], dhlAnswers: [3, new Error('502')] });
    await settled(2, 3);

    alerts.refresh();
    TestBed.tick();
    await Promise.resolve();

    expect(alerts.count()).toBe(2);
    expect(alerts.dhlCount()).toBe(3);
  });
});
