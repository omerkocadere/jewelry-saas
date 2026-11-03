import { computed, effect, inject, Service, signal } from '@angular/core';
import type {
  NotificationDto,
  NotificationSseEvent,
  OrderArrival,
  OrdersChanged,
} from '@core/api/models';
import { NotificationsService } from '@core/api/notifications/notifications.service';
import { SessionStore } from '@core/state';
import { openSseStream, parseSseData, sseBackoff } from '@core/utils/sse.utils';
import { Subject } from 'rxjs';

@Service()
export class NotificationManager {
  private readonly notificationsClient = inject(NotificationsService);
  private readonly sessionStore = inject(SessionStore);

  readonly #notifications = signal<NotificationDto[]>([]);
  /** Server-owned list — only the SSE stream and this service's own commands may write it. */
  readonly notifications = this.#notifications.asReadonly();
  readonly unreadCount = computed(() => this.notifications().filter((n) => !n.isRead).length);

  readonly #sseEvents = new Subject<NotificationSseEvent>();
  /** Fires for each raw SSE notification event — use this to react to new notifications
   *  without triggering on read/clear operations that also mutate the notifications signal. */
  readonly sseEvents$ = this.#sseEvents.asObservable();

  readonly #orderArrivals = new Subject<OrderArrival>();
  /** A tenant's new orders, which ride this stream for a user of a tenant — the order panel's ring reads them
   *  (`OrderArrivals`). One stream per tab: a second one per tab filled a browser's six HTTP/1.1 connections. */
  readonly orderArrivals$ = this.#orderArrivals.asObservable();

  readonly #orderChanges = new Subject<OrdersChanged>();
  /** The tenant's orders already on the panel changed in one save — by the web-shop sync, in the panel, this tab's own
   *  included. A page that shows orders asks for its whole list again; the duplicate count, only when the save may have
   *  changed the duplicates (`duplicatesMayChange`). */
  readonly orderChanges$ = this.#orderChanges.asObservable();

  readonly #streamResynced = new Subject<void>();
  /** Fires when the SSE stream seeds its server snapshot after a *re*connect.
   *  Consumers with server-derived state can revalidate after missed sleep/offline events.
   *  Not for the tab's first stream: it opens beside the page's own first reads, so there is nothing they missed. */
  readonly streamResynced$ = this.#streamResynced.asObservable();

  private eventSource: EventSource | null = null;
  /** Whether this tab has tried a stream before. The first one's snapshot is what the page just read; every later one —
   *  after a drop, a sleep, the server letting the tab go, or for another user — has a gap behind it. */
  private hasConnected = false;
  private reconnectTimer: ReturnType<typeof setTimeout> | null = null;
  private readonly backoff = sseBackoff();

  /**
   * Whose stream is open: the signed-in user's id, or null while nobody is signed in.
   *
   * <p>The id, not `isAuthenticated`. The server binds a stream to the user its cookie named when it
   * opened, and impersonation — and leaving it — swaps the cookie and the profile without a sign-out,
   * so `isAuthenticated` reads true straight through the switch. Keyed on that, the bell went on
   * listening as the SuperAdmin while the screen acted as the tenant's user; and after a refresh
   * mid-impersonation it went on listening as that user once the SuperAdmin was back. A primitive, so
   * a profile refetch for the same user is equal and leaves the stream alone.</p>
   */
  readonly #streamOwner = computed(() =>
    this.sessionStore.isAuthenticated() ? (this.sessionStore.user()?.id ?? null) : null,
  );

  constructor() {
    // The stream mirrors the session: connect on login, reconnect when the user changes under it,
    // and tear down both on logout (cleanup runs before the effect re-executes) and on service
    // destruction — the latter is what a plain takeUntilDestroyed() subscription could never do,
    // since it only stops the subscription and leaves the EventSource and reconnect timer alive.
    //
    // The body does exactly one thing: sync signal state to an imperative, non-signal API
    // (EventSource). That is the use Angular's docs sanction for effect() — it derives nothing, so
    // it can't turn into state propagation that a computed() should own.
    effect((onCleanup) => {
      if (this.#streamOwner() === null) return;

      this.connect();
      onCleanup(() => this.disconnect());
    });
  }

  private connect(): void {
    if (this.eventSource) return;

    const returning = this.hasConnected;
    this.hasConnected = true;
    this.eventSource = openSseStream('/api/Notifications/stream');

    // 'open' fires exactly once per successful (re)connect — the real signal that the backoff
    // should reset, rather than waiting for the first message to arrive.
    this.eventSource.addEventListener('open', () => this.backoff.reset());

    this.eventSource.addEventListener('initial-state', (event) => {
      const items = parseSseData<NotificationDto[]>(event);
      if (!items) return;

      this.#notifications.set(items);
      // The page's first reads and the first stream start together: asking again a second later, as every order page and
      // badge does on this signal, repeats what was just read (four order-list requests became eight on every load).
      if (returning) this.#streamResynced.next();
    });

    this.eventSource.addEventListener('notification', (event) => {
      const data = parseSseData<NotificationSseEvent>(event);
      if (!data) return;

      const incoming: NotificationDto = {
        id: data.notificationId,
        type: data.type,
        referenceId: data.referenceId,
        payload: data.payload,
        isRead: false,
        created: data.created,
      };
      // Deduplicate: initial-state and notification events can overlap in a rare race condition
      this.#notifications.update((prev) =>
        prev.some((n) => n.id === incoming.id) ? prev : [incoming, ...prev],
      );
      this.#sseEvents.next(data);
    });

    this.eventSource.addEventListener('order-arrived', (event) => {
      const arrival = parseSseData<OrderArrival>(event);
      if (arrival) this.#orderArrivals.next(arrival);
    });

    this.eventSource.addEventListener('order-changed', (event) => {
      const change = parseSseData<OrdersChanged>(event);
      if (change) this.#orderChanges.next(change);
    });

    // We bypass the browser's built-in EventSource retry and reconnect on our own backoff,
    // so every error closes the stream first.
    this.eventSource.addEventListener('error', () => {
      this.eventSource?.close();
      this.eventSource = null;
      this.scheduleReconnect();
    });
  }

  private scheduleReconnect(): void {
    if (this.reconnectTimer) clearTimeout(this.reconnectTimer);

    // Each wait doubles the next; the stream's 'open' puts it back at the first.
    this.reconnectTimer = setTimeout(() => {
      this.reconnectTimer = null;
      if (this.sessionStore.isAuthenticated()) this.connect();
    }, this.backoff.next());
  }

  /**
   * Closes the stream and drops the cached snapshot. Only the effect's cleanup calls this — i.e.
   * logout or service destruction — and the list is session-scoped, so a logged-out user must
   * never keep seeing the previous session's notifications.
   */
  private disconnect(): void {
    this.eventSource?.close();
    this.eventSource = null;
    if (this.reconnectTimer) {
      clearTimeout(this.reconnectTimer);
      this.reconnectTimer = null;
    }
    // The next session starts its own schedule, not the tail of this one's failures.
    this.backoff.reset();
    this.#notifications.set([]);
  }

  markAllRead(): void {
    this.notificationsClient.markNotificationsRead().subscribe(() => {
      this.#notifications.update((prev) => prev.map((n) => ({ ...n, isRead: true })));
    });
  }

  /** Permanently deletes all of the user's notifications (bell "clear all"). */
  clearAll(): void {
    this.notificationsClient.deleteNotifications().subscribe(() => this.#notifications.set([]));
  }

  markOneRead(id: number): void {
    const notification = this.notifications().find((n) => n.id === id);
    if (!notification || notification.isRead) return;

    this.notificationsClient.markNotificationRead(id).subscribe(() => {
      this.#notifications.update((prev) =>
        prev.map((n) => (n.id === id ? { ...n, isRead: true } : n)),
      );
    });
  }
}
