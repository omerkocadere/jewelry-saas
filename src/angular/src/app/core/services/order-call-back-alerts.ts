import { DestroyRef, inject, Service, signal } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { heldCount } from '@core/utils/resource-value';
import { msUntilTenantMidnight } from '@shared/utils/date-range';
import { auditTime, filter, fromEvent, map, merge } from 'rxjs';
import { OrderArrivals } from './order-arrivals';

/** How long a burst of arrivals — an ikas import publishes one per order — is gathered into one count. */
const RECOUNT_MS = 1_000;

/** A beat past the midnight, so the server's own clock has turned too. */
const MIDNIGHT_SLACK_MS = 2_000;

/**
 * The orders whose call-back day has come — today or gone by, on the tenant's day — and nobody has called: the line over
 * the order list that opens them ("N arama günü geldi"). Counted over the whole tenant, so it stays while other filters
 * narrow the list.
 *
 * <p><b>Read off the list's own question</b> ("Aranacaklar", the due form, one row asked for its `totalCount`), so the
 * count and the list it opens cannot disagree. Counted again when an order arrives or changes — here, in a colleague's
 * browser or by the web-shop sync — when the notification stream comes back, on {@link refresh} after this tab changed
 * an order, when the tab is looked at again, and at the tenant's midnight: a day turning over is the one thing that makes
 * an order due with nothing happening to it, and a counter's tab stays open all night.</p>
 */
@Service()
export class OrderCallBackAlerts {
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
          { CallBack: 'Due', PageNumber: 1, PageSize: 1 },
          // A badge that failed to re-count keeps its number; a toast for it would interrupt whatever page is open.
          suppressErrors(),
        )
        .pipe(map((page) => page.totalCount)),
  });

  /** The orders whose call-back day has come; 0 for a session with no order panel. */
  readonly count = heldCount(this.counted, this.countResource);

  constructor() {
    const arrivals = inject(OrderArrivals);
    merge(
      arrivals.arrived$,
      arrivals.changed$,
      arrivals.resynced$,
      fromEvent(document, 'visibilitychange').pipe(filter(() => !document.hidden)),
    )
      .pipe(auditTime(RECOUNT_MS), takeUntilDestroyed())
      .subscribe(() => this.refresh());

    this.countAtMidnight(inject(DestroyRef));
  }

  /** Counts again — after this tab saved, cancelled or changed an order's call-back. */
  refresh(): void {
    this.tick.update((tick) => tick + 1);
  }

  /** Counts again each time the tenant's day turns over, as long as the service lives. */
  private countAtMidnight(destroyed: DestroyRef): void {
    let timer: ReturnType<typeof setTimeout> | undefined;
    const arm = () => {
      timer = setTimeout(() => {
        this.refresh();
        arm();
      }, msUntilTenantMidnight() + MIDNIGHT_SLACK_MS);
    };
    arm();
    destroyed.onDestroy(() => clearTimeout(timer));
  }
}
