import { inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { TransferRequestsClient } from '@core/api/api-client';
import { NotificationManager } from '@core/services/notification-manager';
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
 * Trigger: we subscribe to {@link NotificationManager.sseEvents$} filtered to transfer
 * types only — this avoids the DB round-trip that the old approach fired on every
 * mark-read or clear-all notification mutation.
 */
@Injectable({ providedIn: 'root' })
export class TransferAlertsStore {
  private readonly notificationManager = inject(NotificationManager);
  private readonly client = inject(TransferRequestsClient);
  private readonly session = inject(SessionStore);

  /** Pending transfer requests awaiting the current user's review. Feeds the menu badge. */
  readonly pendingCount = signal(0);

  constructor() {
    // Re-count on every new SSE notification — all current notification types are transfer
    // events, so no filtering needed. This avoids the DB round-trip fired by the old approach
    // on mark-read/clear-all mutations that don't affect the pending count.
    this.notificationManager.sseEvents$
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
