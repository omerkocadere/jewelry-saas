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
 * The orders that may be the same purchase taken twice ("Mükerrer olabilir") and nobody has settled: the count on the
 * "Siparişler" menu row and the line over the order list that opens them. Shipped ones too — the rule's own; an order
 * leaves the count by "Bu mükerrer değil", a cancel or a return.
 *
 * <p><b>Read off the list's own question</b> ("Mükerrerler", one row asked for its `totalCount`), so the count and the
 * list it opens cannot disagree. Counted again when an order arrives or changes — here, in a colleague's browser or by
 * the web-shop sync — when the notification stream comes back, and on {@link refresh} after this tab changed an
 * order.</p>
 */
@Service()
export class OrderDuplicateAlerts {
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
          { DuplicatesOnly: true, PageNumber: 1, PageSize: 1 },
          // A badge that failed to re-count keeps its number; a toast for it would interrupt whatever page is open.
          suppressErrors(),
        )
        .pipe(map((page) => page.totalCount)),
  });

  /** The orders that may duplicate another; 0 for a session with no order panel. */
  readonly count = heldCount(this.counted, this.countResource);

  constructor() {
    const arrivals = inject(OrderArrivals);
    merge(arrivals.arrived$, arrivals.changed$, arrivals.resynced$)
      .pipe(auditTime(RECOUNT_MS), takeUntilDestroyed())
      .subscribe(() => this.refresh());
  }

  /** Counts again — after this tab saved, cancelled or dismissed an order. */
  refresh(): void {
    this.tick.update((tick) => tick + 1);
  }
}
