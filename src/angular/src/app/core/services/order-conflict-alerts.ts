import { inject, Service, signal } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { heldCount } from '@core/utils/resource-value';
import { auditTime, map, merge } from 'rxjs';
import { OrderArrivals } from './order-arrivals';

/** How long a burst of arrivals — an ikas import publishes one per order — is gathered into one count. */
const RECOUNT_MS = 1_000;

/**
 * The web orders cancelled here that ikas has not cancelled — "Çakışma" — and nobody has settled: the line over the order
 * list that opens them ("N sipariş çakışıyor"), the tenant's list of cancels still to be made in ikas. Counted over the
 * whole tenant, so it stays while other filters narrow the list. An order leaves the count by being reopened, when the tenant
 * cancels it in ikas too, or when its parcel comes back.
 *
 * <p><b>Read off the list's own question</b> ("Çakışmalar", one row asked for its `totalCount`), so the count and the list
 * it opens cannot disagree. Counted again when an order arrives or changes — here, in a colleague's browser or by the
 * web-shop sync, which is how ikas's shipping reaches the panel at all — when the notification stream comes back, and on
 * {@link refresh} after this tab cancelled or reopened an order.</p>
 */
@Service()
export class OrderConflictAlerts {
  private readonly api = inject(OrderTrackingService);
  private readonly session = inject(SessionStore);

  /** Bumped by {@link refresh}: a params change restarts the count in any state, where `reload()` is a no-op while loading. */
  private readonly tick = signal(0);

  /** Whether this session has an order panel: a tenant's user whose plan includes it — the endpoint's own gate. */
  private readonly counted = () =>
    this.session.hasTenantRole() && this.session.canUseModule('OrderTracking');

  private readonly countResource = rxResource({
    params: () => (this.counted() ? { tick: this.tick() } : undefined),
    stream: () =>
      this.api
        .getTrackedOrders(
          { ConflictsOnly: true, PageNumber: 1, PageSize: 1 },
          // A count that failed to refresh keeps its number; a toast for it would interrupt whatever page is open.
          suppressErrors(),
        )
        .pipe(map((page) => page.totalCount)),
  });

  /** The orders in conflict with ikas; 0 for a session with no order panel. */
  readonly count = heldCount(this.counted, this.countResource);

  constructor() {
    const arrivals = inject(OrderArrivals);
    merge(arrivals.arrived$, arrivals.changed$, arrivals.resynced$)
      .pipe(auditTime(RECOUNT_MS), takeUntilDestroyed())
      .subscribe(() => this.refresh());
  }

  /** Counts again — after this tab cancelled or reopened an order. */
  refresh(): void {
    this.tick.update((tick) => tick + 1);
  }
}
