import { inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { TransferRequestsClient } from '@core/api/api-client';
import { NotificationManager } from '@core/services/notification-manager';
import { merge } from 'rxjs';
import { SessionStore } from './session.store';

/**
 * Drives the sidebar "Transfers" menu badge.
 *
 * Badge semantics: the number of **Pending transfer requests awaiting the current
 * user's review** — an action counter, NOT a notification-read counter. It reflects
 * real outstanding work, so it only drops when a request is actually approved/rejected
 * (by anyone), never on merely glancing at the list.
 *
 * Source of truth: the existing paginated transfer query (`status=Pending`), read only
 * for its `totalCount`. StockOfficers are scoped to requests targeting their own store;
 * TenantAdmins see every Pending request in the tenant.
 *
 * Trigger: we refresh the badge in two cases:
 * 1. a live SSE notification arrives
 * 2. the notification stream reconnects and sends its initial snapshot again
 *
 * We do not refresh on every local bell change such as mark-read or clear-all, because
 * those actions do not change how many Pending transfers are awaiting review.
 *
 * The reconnect snapshot matters because a browser that wakes from sleep may miss the
 * live event that removed a Pending transfer, so we re-query the real count after reconnect.
 */
@Injectable({ providedIn: 'root' })
export class TransferAlertsStore {
  private readonly notificationManager = inject(NotificationManager);
  private readonly client = inject(TransferRequestsClient);
  private readonly session = inject(SessionStore);

  /** Pending transfer requests awaiting the current user's review. Feeds the menu badge. */
  readonly pendingCount = signal(0);

  constructor() {
    // Re-count on live notifications and on reconnect snapshots. Browsers usually
    // re-open EventSource after sleep and receive only initial-state, not the missed
    // live notification events; the snapshot trigger closes that badge drift.
    merge(this.notificationManager.sseEvents$, this.notificationManager.streamResynced$)
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.refresh());

    // Fetch on login; clear on logout (no tenant context, nothing to await).
    toObservable(this.session.isAuthenticated)
      .pipe(takeUntilDestroyed())
      .subscribe((isAuthenticated) => {
        if (isAuthenticated) {
          this.refresh();
        } else {
          this.pendingCount.set(0);
        }
      });
  }

  /**
   * Re-fetches the pending count. Safe to call after the user's own approve/reject/create
   * so the badge updates instantly without waiting for the SSE round-trip.
   */
  refresh(): void {
    // Only reviewers (TenantAdmin / StockOfficer) have an approval queue.
    if (!this.session.canManageStore()) {
      this.pendingCount.set(0);
      return;
    }

    // StockOfficers only review requests targeting their own store; TenantAdmins see all.
    const targetStoreId = this.session.isStockOfficer()
      ? (this.session.storeId() ?? undefined)
      : undefined;

    this.client
      .getTransferRequests(
        'Pending',
        undefined, // sourceStoreId
        targetStoreId,
        undefined, // createdAfter
        undefined, // createdBefore
        undefined, // requestedByUserIds
        undefined, // reviewedByUserIds
        1, // pageNumber
        1, // pageSize — we only need totalCount, not the rows
      )
      .subscribe({ next: (res) => this.pendingCount.set(res.totalCount) });
  }
}
