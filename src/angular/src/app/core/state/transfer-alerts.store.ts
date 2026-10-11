import { inject, linkedSignal, type Resource, Service, signal, type Signal } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import type { NotificationType } from '@core/api/models';
import { TransferRequestsService } from '@core/api/transfer-requests/transfer-requests.service';
import { VaultTransfersService } from '@core/api/vault-transfers/vault-transfers.service';
import { NotificationManager } from '@core/services/notification-manager';
import { map } from 'rxjs';
import { SessionStore } from './session.store';

/**
 * A product transfer's events: the only ones that can move its count. The online orders' invoicing
 * rings the same bell, and a re-count for it would only ask the server again for the same number.
 */
const PRODUCT_TRANSFER_NOTIFICATIONS: ReadonlySet<NotificationType> = new Set<NotificationType>([
  'TransferRequestCreated',
  'TransferRequestApproved',
  'TransferRequestRejected',
]);

/** A kasa transfer's events — its own, for the reason {@link PRODUCT_TRANSFER_NOTIFICATIONS} gives. */
const VAULT_TRANSFER_NOTIFICATIONS: ReadonlySet<NotificationType> = new Set<NotificationType>([
  'VaultTransferCreated',
  'VaultTransferApproved',
  'VaultTransferRejected',
  'VaultTransferCancelled',
]);

/**
 * Drives the sidebar badges of the two transfer screens: "Ürün Transferleri" (products between
 * stores) and "Kasa Transferleri" (valuables between kasas).
 *
 * Badge semantics: the number of **Pending transfer requests awaiting the current
 * user's review** — an action counter, NOT a notification-read counter. It reflects
 * real outstanding work, so it only drops when a request is actually approved, rejected or taken
 * back (by anyone), never on merely glancing at the list.
 *
 * Source of truth: the existing paginated transfer queries, read only for their `totalCount`.
 * Products: `status=Pending`; StockOfficers are scoped to requests targeting their own store,
 * TenantAdmins see every Pending request in the tenant. Kasa: `awaitingMyReview`, which the
 * server answers with the review's own rule — works the target kasa, did not start it.
 *
 * Trigger: we refresh a badge in two cases:
 * 1. a live SSE notification of its own kind arrives — a product approval cannot move the kasa
 *    count, nor the other way round, so neither re-asks for the other's
 * 2. the notification stream reconnects and sends its initial snapshot again — both, since either
 *    may have moved while the browser slept
 *
 * We do not refresh on every local bell change such as mark-read or clear-all, because
 * those actions do not change how many Pending transfers are awaiting review.
 *
 * The reconnect snapshot matters because a browser that wakes from sleep may miss the
 * live event that removed a Pending transfer, so we re-query the real count after reconnect.
 */
@Service()
export class TransferAlertsStore {
  private readonly notificationManager = inject(NotificationManager);
  private readonly client = inject(TransferRequestsService);
  private readonly vaultClient = inject(VaultTransfersService);
  private readonly session = inject(SessionStore);

  /**
   * Bumped by {@link refreshProducts}. Part of `params` rather than a `reload()` call because
   * `ResourceRef.reload()` is a documented no-op while the resource is `idle` or `loading` — a
   * refresh triggered in the moment right after login, when the first load is still in flight, would
   * be dropped and the badge would keep the pre-event count. A params change restarts the fetch in
   * any state.
   */
  private readonly productTick = signal(0);

  /** Bumped by {@link refreshVaults} — the kasa count's own, like {@link productTick}. */
  private readonly vaultTick = signal(0);

  /**
   * `undefined` params park the resource in `idle` and never call the loader — the built-in way to
   * say "there is nothing to fetch". Anyone without an approval queue (not authenticated, or
   * authenticated without TenantAdmin/StockOfficer) lands there, which also covers login/logout
   * without a separate subscription: canManageStore() derives from the user profile, so it already
   * reads false while logged out.
   */
  private readonly pendingCountResource = rxResource({
    params: () =>
      // Transfers are the counter's: a plan without it has no queue, and its endpoint answers 403.
      this.session.canManageStore() && this.session.canUseModule('Core')
        ? {
            // StockOfficers only review requests targeting their own store; TenantAdmins see all.
            targetStoreId: this.session.isStockOfficer()
              ? (this.session.storeId() ?? undefined)
              : undefined,
            tick: this.productTick(),
          }
        : undefined,
    stream: ({ params }) =>
      this.client
        .getTransferRequests({
          Status: 'Pending',
          TargetStoreId: params.targetStoreId,
          PageNumber: 1,
          PageSize: 1, // only totalCount is read, never the rows
        })
        .pipe(map((res) => res.totalCount)),
  });

  /** Pending transfer requests awaiting the current user's review. Feeds the menu badge. */
  readonly pendingCount = this.heldCount(
    () => this.session.canManageStore(),
    this.pendingCountResource,
  );

  /**
   * Kasa transfers awaiting this user. Every shop role may have one — whoever works a target kasa
   * accepts — so this asks `hasTenantRole`, the mirror of the endpoint's policy, and not
   * `canManageStore`, which keeps a seller out of the product queue they have no part in.
   */
  private readonly vaultPendingCountResource = rxResource({
    params: () =>
      this.session.hasTenantRole() && this.session.canUseModule('Core')
        ? { tick: this.vaultTick() }
        : undefined,
    stream: () =>
      this.vaultClient
        .getTransfers({ AwaitingMyReview: true, PageNumber: 1, PageSize: 1 })
        .pipe(map((res) => res.totalCount)),
  });

  /** Kasa transfers awaiting the current user's acceptance. Feeds the menu badge. */
  readonly vaultPendingCount = this.heldCount(
    () => this.session.hasTenantRole(),
    this.vaultPendingCountResource,
  );

  constructor() {
    // Re-count on live notifications and on reconnect snapshots. Browsers usually
    // re-open EventSource after sleep and receive only initial-state, not the missed
    // live notification events; the snapshot trigger closes that badge drift.
    this.notificationManager.sseEvents$.pipe(takeUntilDestroyed()).subscribe(({ type }) => {
      if (PRODUCT_TRANSFER_NOTIFICATIONS.has(type)) this.refreshProducts();
      if (VAULT_TRANSFER_NOTIFICATIONS.has(type)) this.refreshVaults();
    });

    this.notificationManager.streamResynced$.pipe(takeUntilDestroyed()).subscribe(() => {
      this.refreshProducts();
      this.refreshVaults();
    });
  }

  /**
   * Re-fetches the product transfers' pending count. Safe to call after the user's own
   * approve/reject/create so the badge updates instantly without waiting for the SSE round-trip.
   */
  refreshProducts(): void {
    this.productTick.update((tick) => tick + 1);
  }

  /** Re-fetches the kasa transfers' pending count — {@link refreshProducts}, for the other queue. */
  refreshVaults(): void {
    this.vaultTick.update((tick) => tick + 1);
  }

  /**
   * A badge's count, held through the moments its resource has none of its own.
   *
   * Reading `value()` of an errored resource throws (ResourceValueError), and falling back to 0
   * would make one failed refetch — a 502 from a restarting backend, a dropped connection —
   * silently erase the badge until some later event happens to reload it. A count that is briefly
   * stale beats a count that is wrong. (Not `heldValue`: that one lets go of its value on a
   * failure, which is exactly what a badge must not do.)
   *
   * "No queue" is reported as a definite 0 rather than an unknown, so the held value cannot outlive
   * the session that produced it: on logout `allowed` goes false and the count drops immediately,
   * instead of being carried into the next user's first paint.
   */
  private heldCount(allowed: () => boolean, counted: Resource<number | undefined>): Signal<number> {
    return linkedSignal<number | null, number>({
      source: () => {
        if (!allowed()) return 0;
        return counted.hasValue() ? counted.value() : null;
      },
      computation: (count, previous) => count ?? previous?.value ?? 0,
    });
  }
}
