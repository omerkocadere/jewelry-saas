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

function setUp(options: { modules?: TenantModule[]; answers?: (number | Error)[] } = {}) {
  const answers = [...(options.answers ?? [2])];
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
            const answer = answers.length > 1 ? answers.shift()! : answers[0];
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
  const settled = async (count: number) =>
    vi.waitFor(() => {
      TestBed.tick();
      expect(alerts.count()).toBe(count);
    });
  return { alerts, asked, arrived$, changed$, resynced$, modules, settled };
}

describe('OrderConflictAlerts', () => {
  // Cancelled here while ikas's parcel has left — the "Çakışmalar" list's own number.
  it('counts the orders in conflict with ikas, and reads no rows', async () => {
    const { asked, settled } = setUp();

    await settled(2);

    expect(asked).toEqual([{ ConflictsOnly: true, PageNumber: 1, PageSize: 1 }]);
  });

  // A plan without the order panel has no such list, and its endpoint answers 403: nothing is asked.
  it('asks nothing for a tenant without the order panel', async () => {
    const { alerts, asked } = setUp({ modules: ['Core'] });

    TestBed.tick();
    await Promise.resolve();

    expect(asked).toEqual([]);
    expect(alerts.count()).toBe(0);
  });

  // The sync is what tells the panel ikas shipped an order the tenant cancelled: an arrival or a change may make one,
  // and the stream coming back may have missed either.
  it('counts again when an order arrives, when one changes and when the stream comes back', async () => {
    vi.useFakeTimers();
    try {
      const { asked, arrived$, changed$, resynced$, settled } = setUp({ answers: [1, 2, 3, 4] });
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

      // An import's burst is one count, not one per order.
      expect(asked).toHaveLength(4);
    } finally {
      vi.useRealTimers();
    }
  });

  // A failed re-count — a restarting backend — keeps the last number rather than dropping the warning.
  it('keeps the last count through a failed re-count', async () => {
    const { alerts, settled } = setUp({ answers: [2, new Error('502')] });
    await settled(2);

    alerts.refresh();
    TestBed.tick();
    await Promise.resolve();

    expect(alerts.count()).toBe(2);
  });
});
