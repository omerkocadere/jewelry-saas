import { computed, effect, inject, Service, signal } from '@angular/core';
import type { NotificationDto, NotificationSseEvent } from '@core/api/models';
import { NotificationsService } from '@core/api/notifications/notifications.service';
import { SessionStore } from '@core/state';
import { environment } from '@environments/environment';
import { parseSseData } from '@shared/utils/sse.utils';
import { Subject } from 'rxjs';

/** Wait this long before the first reconnect attempt if the SSE connection drops. */
const INITIAL_RECONNECT_DELAY_MS = 5_000;
/** Repeated failures double the delay (10s, 20s) but never wait longer than this — reconnect-spam guard. */
const MAX_RECONNECT_DELAY_MS = 30_000;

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

  readonly #streamResynced = new Subject<void>();
  /** Fires when the SSE stream seeds its server snapshot after connect/reconnect.
   *  Consumers with server-derived state can revalidate after missed sleep/offline events. */
  readonly streamResynced$ = this.#streamResynced.asObservable();

  private eventSource: EventSource | null = null;
  private reconnectTimer: ReturnType<typeof setTimeout> | null = null;
  private reconnectDelay = INITIAL_RECONNECT_DELAY_MS;

  constructor() {
    // The stream mirrors the session: connect on login, and tear down both on logout (cleanup runs
    // before the effect re-executes) and on service destruction — the latter is what a plain
    // takeUntilDestroyed() subscription could never do, since it only stops the subscription and
    // leaves the EventSource and reconnect timer alive.
    //
    // The body does exactly one thing: sync signal state to an imperative, non-signal API
    // (EventSource). That is the use Angular's docs sanction for effect() — it derives nothing and
    // writes no signal, so it can't turn into state propagation that a computed() should own.
    effect((onCleanup) => {
      if (!this.sessionStore.isAuthenticated()) return;

      this.connect();
      onCleanup(() => this.disconnect());
    });
  }

  private connect(): void {
    if (this.eventSource) return;

    // EventSource is a native browser API: it never passes through HttpClient, so neither the
    // generated client nor the interceptors apply. This is one of the few places a route and its
    // origin are composed by hand.
    this.eventSource = new EventSource(`${environment.apiUrl}/api/Notifications/stream`, {
      withCredentials: true,
    });

    // 'open' fires exactly once per successful (re)connect — the real signal that the backoff
    // should reset, rather than waiting for the first message to arrive.
    this.eventSource.addEventListener('open', () => {
      this.reconnectDelay = INITIAL_RECONNECT_DELAY_MS;
    });

    this.eventSource.addEventListener('initial-state', (event) => {
      const items = parseSseData<NotificationDto[]>(event);
      if (!items) return;

      this.#notifications.set(items);
      this.#streamResynced.next();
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

    this.reconnectTimer = setTimeout(() => {
      this.reconnectTimer = null;
      // Grow the backoff before retrying; the next frame that actually arrives resets it.
      this.reconnectDelay = Math.min(this.reconnectDelay * 2, MAX_RECONNECT_DELAY_MS);
      if (this.sessionStore.isAuthenticated()) this.connect();
    }, this.reconnectDelay);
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
