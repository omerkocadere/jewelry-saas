import { inject, Service, signal } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import type { GetTrackedOrdersParams } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { heldCount } from '@core/utils/resource-value';
import { auditTime, map, merge } from 'rxjs';
import { OrderArrivals } from './order-arrivals';

/** How long a burst of arrivals — an ikas import publishes one per order — is gathered into one count. */
const RECOUNT_MS = 1_000;

/**
 * The two conflicts the lines over the order list open, each counted apart over the whole tenant, so a number stays while
 * other filters narrow the list:
 *
 * <ul>
 * <li>{@link count}: the web orders cancelled here that ikas has not cancelled — "Çakışma", "N sipariş çakışıyor", the
 * tenant's list of cancels still to be made in ikas. An order leaves it by being reopened, or when the tenant cancels it in
 * ikas too.</li>
 * <li>{@link dhlCount}: the cancelled orders that still hold a parcel of DHL's export — "DHL çakışma", the parcels to stop.
 * An order leaves it by being reopened, or when its match is taken off.</li>
 * </ul>
 *
 * <p><b>Read off each list's own question</b> ("Çakışmalar", "DHL çakışmaları", one row asked for its `totalCount`), so a
 * count and the list it opens cannot disagree. Counted again when an order arrives or changes — here, in a colleague's
 * browser or by the web-shop sync, which is how ikas's shipping reaches the panel at all — when the notification stream comes
 * back, and on {@link refresh} after this tab cancelled, reopened or untied an order.</p>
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

  /** One list's `totalCount`, asked as one row; a count that failed to refresh keeps its number, with no toast over the page. */
  private countOf(list: Pick<GetTrackedOrdersParams, 'ConflictsOnly' | 'DhlConflictsOnly'>) {
    return rxResource({
      params: () => (this.counted() ? { tick: this.tick() } : undefined),
      stream: () =>
        this.api
          .getTrackedOrders({ ...list, PageNumber: 1, PageSize: 1 }, suppressErrors())
          .pipe(map((page) => page.totalCount)),
    });
  }

  private readonly countResource = this.countOf({ ConflictsOnly: true });
  private readonly dhlCountResource = this.countOf({ DhlConflictsOnly: true });

  /** The orders in conflict with ikas; 0 for a session with no order panel. */
  readonly count = heldCount(this.counted, this.countResource);

  /** The cancelled orders that still hold a parcel of DHL's export; 0 for a session with no order panel. */
  readonly dhlCount = heldCount(this.counted, this.dhlCountResource);

  constructor() {
    const arrivals = inject(OrderArrivals);
    merge(arrivals.arrived$, arrivals.changed$, arrivals.resynced$)
      .pipe(auditTime(RECOUNT_MS), takeUntilDestroyed())
      .subscribe(() => this.refresh());
  }

  /** Counts both again — after this tab cancelled, reopened or untied an order. */
  refresh(): void {
    this.tick.update((tick) => tick + 1);
  }
}
