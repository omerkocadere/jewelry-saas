import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { GetTrackedOrdersParams, OrderArrival, OrdersChanged } from '@core/api/models';
import type { TenantModule } from '@core/constants';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { SessionStore } from '@core/state';
import { of, Subject, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { OrderArrivals } from './order-arrivals';
import { OrderDuplicateAlerts } from './order-duplicate-alerts';

function setUp(options: { modules?: TenantModule[]; answers?: (number | Error)[] } = {}) {
  const answers = [...(options.answers ?? [3])];
  const asked: GetTrackedOrdersParams[] = [];
  const arrived$ = new Subject<OrderArrival>();
  const changed$ = new Subject<OrdersChanged>();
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
  const alerts = TestBed.inject(OrderDuplicateAlerts);
  const settled = async (count: number) =>
    vi.waitFor(() => {
      TestBed.tick();
      expect(alerts.count()).toBe(count);
    });
  /** Lets the gathering window of a burst pass, so whatever it asks for is asked. */
  const quiet = async () => {
    await vi.advanceTimersByTimeAsync(1_000);
    TestBed.tick();
  };
  return { alerts, asked, arrived$, changed$, resynced$, settled, quiet };
}

const arrival: OrderArrival = { orderId: 41, enteredBy: null };

describe('OrderDuplicateAlerts', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  // Every order the rule flags and nobody dismissed, shipped ones too — the "Mükerrerler" list's own number, read with
  // no rows.
  it('counts_on_start', async () => {
    const { asked, settled } = setUp();

    await settled(3);

    expect(asked).toEqual([{ DuplicatesOnly: true, PageNumber: 1, PageSize: 1 }]);
  });

  // A new order may be the second of a pair. An import's burst is one count, not one per order.
  it('counts_on_an_arrival', async () => {
    const { asked, arrived$, settled, quiet } = setUp({ answers: [1, 2] });
    await settled(1);

    arrived$.next(arrival);
    arrived$.next({ ...arrival, orderId: 42 });
    await quiet();

    await settled(2);
    expect(asked).toHaveLength(2);
  });

  // The stream coming back may have missed an arrival or a change.
  it('counts_on_a_resync', async () => {
    const { asked, resynced$, settled, quiet } = setUp({ answers: [1, 2] });
    await settled(1);

    resynced$.next();
    await quiet();

    await settled(2);
    expect(asked).toHaveLength(2);
  });

  // A cancel, a dismissal, an edit of the customer, the day or the pieces — in this tab, a colleague's or by the
  // web-shop sync: the server says the save may have changed the pairs.
  it('counts_on_a_change_that_may_change_duplicates', async () => {
    const { asked, changed$, settled, quiet } = setUp({ answers: [1, 2] });
    await settled(1);

    changed$.next({ orderIds: [41], duplicatesMayChange: true });
    await quiet();

    await settled(2);
    expect(asked).toHaveLength(2);
  });

  // The owner moved the duplicate window: the change names no order, and every order's pairs may read otherwise.
  it('counts_on_a_window_change', async () => {
    const { asked, changed$, settled, quiet } = setUp({ answers: [1, 2] });
    await settled(1);

    changed$.next({ orderIds: [], duplicatesMayChange: true });
    await quiet();

    await settled(2);
    expect(asked).toHaveLength(2);
  });

  // A stage, a call, a note, a parcel leaving or arriving, a piece's choice: every open tab would count for nothing.
  it('does_not_count_on_a_change_that_cannot', async () => {
    const { asked, changed$, settled, quiet } = setUp({ answers: [1, 2] });
    await settled(1);

    changed$.next({ orderIds: [41], duplicatesMayChange: false });
    await quiet();

    expect(asked).toHaveLength(1);
    await settled(1);
  });

  // A plan without the order panel has no such list, and its endpoint answers 403: nothing is asked.
  it('asks nothing for a tenant without the order panel', async () => {
    const { alerts, asked, arrived$, quiet } = setUp({ modules: ['Core'] });

    TestBed.tick();
    arrived$.next(arrival);
    await quiet();

    expect(asked).toEqual([]);
    expect(alerts.count()).toBe(0);
  });

  // A failed re-count — a restarting backend — keeps the last number rather than dropping the warning.
  it('keeps the last count through a failed re-count', async () => {
    const { alerts, asked, changed$, settled, quiet } = setUp({ answers: [3, new Error('502')] });
    await settled(3);

    changed$.next({ orderIds: [41], duplicatesMayChange: true });
    await quiet();

    expect(asked).toHaveLength(2);
    expect(alerts.count()).toBe(3);
  });
});
