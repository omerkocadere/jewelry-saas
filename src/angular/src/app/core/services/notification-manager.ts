import { computed, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { API_BASE_URL, NotificationDto, NotificationsClient, NotificationSseEvent } from '@core/api/api-client';
import { SessionStore } from '@core/state';
import { Subject } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class NotificationManager {
  private readonly notificationsClient = inject(NotificationsClient);
  private readonly sessionStore = inject(SessionStore);
  private readonly apiBaseUrl = inject(API_BASE_URL);

  readonly notifications = signal<NotificationDto[]>([]);
  readonly unreadCount = computed(() => this.notifications().filter((n) => !n.isRead).length);

  /** Fires for each raw SSE notification event — use this to react to new notifications
   *  without triggering on read/clear operations that also mutate the notifications signal. */
  readonly sseEvents$ = new Subject<NotificationSseEvent>();

  /** Fires when the SSE stream seeds its server snapshot after connect/reconnect.
   *  Consumers with server-derived state can revalidate after missed sleep/offline events. */
  readonly streamResynced$ = new Subject<void>();

  private eventSource: EventSource | null = null;
  private reconnectTimer: ReturnType<typeof setTimeout> | null = null;
  // Wait 5 seconds before the first reconnect attempt if the SSE connection drops.
  // If reconnect keeps failing, this delay grows (10s, 20s, max 30s) to avoid reconnect spam.
  private reconnectDelay = 5000;

  constructor() {
    toObservable(this.sessionStore.isAuthenticated)
      .pipe(takeUntilDestroyed())
      .subscribe((isAuthenticated) => {
        if (isAuthenticated) {
          this.connect();
        } else {
          this.disconnect();
          this.notifications.set([]);
        }
      });
  }

  private connect(): void {
    if (this.eventSource) return;
    const url = `${this.apiBaseUrl}/api/Notifications/stream`;
    this.eventSource = new EventSource(url, { withCredentials: true });

    this.eventSource.addEventListener('initial-state', (event) => {
      try {
        const items: NotificationDto[] = JSON.parse(event.data as string);
        this.notifications.set(items);
        this.reconnectDelay = 5000;
        this.streamResynced$.next();
      } catch {
        // malformed SSE data — ignore
      }
    });

    this.eventSource.addEventListener('notification', (event) => {
      try {
        const data: NotificationSseEvent = JSON.parse(event.data as string);
        const newNotification: NotificationDto = {
          id: data.notificationId,
          type: data.type,
          referenceId: data.referenceId,
          payload: data.payload,
          isRead: false,
          created: new Date().toISOString(),
        };
        // Deduplicate: initial-state and notification events can overlap in a rare race condition
        this.notifications.update((prev) =>
          prev.some((n) => n.id === newNotification.id) ? prev : [newNotification, ...prev],
        );
        this.sseEvents$.next(data);
        this.reconnectDelay = 5000;
      } catch {
        // malformed SSE data — ignore
      }
    });

    this.eventSource.onerror = () => {
      this.eventSource?.close();
      this.eventSource = null;
      this.scheduleReconnect();
    };
  }

  private scheduleReconnect(): void {
    if (this.reconnectTimer) clearTimeout(this.reconnectTimer);
    this.reconnectTimer = setTimeout(() => {
      this.reconnectDelay = Math.min(this.reconnectDelay * 2, 30000);
      if (this.sessionStore.isAuthenticated()) {
        this.connect();
      }
    }, this.reconnectDelay);
  }

  private disconnect(): void {
    this.eventSource?.close();
    this.eventSource = null;
    if (this.reconnectTimer) {
      clearTimeout(this.reconnectTimer);
      this.reconnectTimer = null;
    }
  }

  markAllRead(): void {
    this.notificationsClient.markNotificationsRead().subscribe({
      next: () => {
        this.notifications.update((prev) => prev.map((n) => ({ ...n, isRead: true })));
      },
    });
  }

  /** Permanently deletes all of the user's notifications (bell "clear all"). */
  clearAll(): void {
    this.notificationsClient.deleteNotifications().subscribe({
      next: () => this.notifications.set([]),
    });
  }

  markOneRead(id: number): void {
    const notification = this.notifications().find((n) => n.id === id);
    if (!notification || notification.isRead) return;

    this.notificationsClient.markNotificationRead(id).subscribe({
      next: () => {
        this.notifications.update((prev) =>
          prev.map((n) => (n.id === id ? { ...n, isRead: true } : n)),
        );
      },
    });
  }
}
