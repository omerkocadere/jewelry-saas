import { DatePipe } from '@angular/common';
import { Component, computed, inject, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import type { NotificationDto, NotificationType } from '@core/api/models';
import { injectT, LanguageManager } from '@core/i18n';
import { INVOICING_NOTIFICATIONS, NotificationManager } from '@core/services/notification-manager';
import { SubscriptionStore } from '@core/state';
import { formatRelativeTime, injectMinuteTick } from '@core/utils/relative-time';
import { SubscriptionAlert } from '../subscription-alert';
// The declarables, not their NgModules: the bell renders inside AppShell, so whatever the modules
// re-export would ride along in the eager bundle unused. Same reasoning as SubscriptionBanner.
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { Popover } from 'primeng/popover';
import { Tooltip } from 'primeng/tooltip';

/**
 * Shape of the (enriched) JSON payload a notification carries — a transfer's, or an online order's
 * invoicing. Every member optional: a row of another kind, or an older one, simply lacks them.
 */
interface NotificationPayload {
  sourceStoreName?: string;
  targetStoreName?: string;
  productCount?: number;
  /** Requester (created) or reviewer (approved/rejected) full name. */
  actorName?: string;
  /** An online order left without an invoice: ikas's id, opened in the order drawer. */
  orderId?: string;
  orderNumber?: string;
  /** Why the automatic invoicing run stopped (`AutoIssueHalt`). */
  reason?: string;
}

/** A notification paired with its decoded payload and label, so the template never computes. */
interface NotificationRow {
  notification: NotificationDto;
  payload: NotificationPayload;
  /** The line under the title: who and where for a transfer, the order or the reason for invoicing. */
  detail: string | null;
  icon: string;
  relativeTime: string;
}



/** Decodes one row's JSON payload; an empty object for malformed/legacy rows. */
function parsePayload(notification: NotificationDto): NotificationPayload {
  try {
    return JSON.parse(notification.payload) as NotificationPayload;
  } catch {
    return {};
  }
}

/** Merged notification bell — combines the old separate subscription-status bell and transfer-feed bell
 *  into one icon/popover. The subscription section renders above the transfer list. */
@Component({
  selector: 'app-notification-bell',
  imports: [ButtonDirective, Popover, Tooltip, DatePipe, Message],
  templateUrl: './notification-bell.html',
})
export class NotificationBell {
  readonly notificationManager = inject(NotificationManager);
  readonly subscriptionStore = inject(SubscriptionStore);
  /** Severity and copy — shared with SubscriptionBanner so the dot's colour and the banner's cannot
   *  disagree about the same subscription state. */
  readonly alert = inject(SubscriptionAlert);
  private readonly router = inject(Router);
  protected readonly t = injectT();

  private readonly popover = viewChild.required<Popover>('op');

  private readonly language = inject(LanguageManager);
  /** "3 minutes ago" has to keep counting while the popover sits open — see `injectMinuteTick`. */
  private readonly tick = injectMinuteTick();

  /**
   * The feed, with every payload decoded and every label built once per list change.
   *
   * The template used to call the parser from an `@let`, which re-ran `JSON.parse` for every row on
   * every change-detection pass of the open popover — for a string that only changes when the SSE
   * stream pushes a new notification.
   *
   * The elapsed-time label was a pure pipe, which froze: its input is a fixed timestamp, so Angular
   * never re-ran it and a row rendered at T+0 still read "less than a minute ago" ten minutes later.
   */
  protected readonly rows = computed<NotificationRow[]>(() => {
    this.tick();
    const locale = this.language.currentDateFnsLocale();
    return this.notificationManager.notifications().map((notification) => {
      const payload = parsePayload(notification);
      return {
        notification,
        payload,
        detail: this.detailOf(notification.type, payload),
        icon: this.iconOf(notification.type),
        relativeTime: formatRelativeTime(notification.created, locale),
      };
    });
  });

  /**
   * The subscription section renders whenever there is a warning — for every role, not only the one
   * that can pay.
   *
   * It used to be TenantAdmin-only while the banner's *payment button* showed to everyone, i.e.
   * exactly backwards: Suspended makes the whole app read-only and Inactive blocks it outright, for
   * every user on the tenant, so staff were the ones left without an explanation. The action is
   * still admin-only — see SubscriptionAlert.canPay — but the state is not.
   */
  readonly showSubscriptionSection = this.subscriptionStore.showNotification;

  /** Dot shows for unread transfers OR an active subscription warning — must not hide the latter
   *  just because unreadCount() is 0. */
  readonly hasAlert = computed(
    () => this.notificationManager.unreadCount() > 0 || this.showSubscriptionSection(),
  );

  /**
   * Subscription severity outranks the default unread-transfers red when it applies.
   *
   * Design-system accent tokens, not numbered palette stops: each token already carries the right
   * stop per colour scheme, whereas `bg-red-600` stayed the same tone on a dark surface.
   */
  readonly dotColorClass = computed(() => {
    if (!this.showSubscriptionSection()) return 'bg-accent-error';
    switch (this.alert.look().severity) {
      case 'danger':
        return 'bg-accent-error';
      case 'warn':
        return 'bg-accent-warn';
      default:
        return 'bg-accent-info';
    }
  });

  togglePanel(event: Event): void {
    this.popover().toggle(event);
  }

  markAllReadAndHide(): void {
    this.notificationManager.markAllRead();
    this.popover().hide();
  }

  clearAllAndHide(): void {
    this.notificationManager.clearAll();
    this.popover().hide();
  }

  /** Marks the notification read and opens what it is about — a transfer, an order, the invoicing settings. */
  open(row: NotificationRow): void {
    const n = row.notification;
    this.notificationManager.markOneRead(n.id);
    this.popover().hide();

    switch (n.type) {
      case 'OrderNotInvoiced':
        // The ikas list reads ?order= and opens the order's drawer, where it is retried or set aside.
        void this.router.navigate(['/marketplace/ikas'], { queryParams: { order: row.payload.orderId } });
        return;
      case 'AutoInvoicingHalted':
        void this.router.navigate(['/marketplace/invoicing']);
        return;
      default:
        // The lazy transfers route reads ?detail= and opens its detail dialog — works from any page.
        void this.router.navigate(['/transfers'], { queryParams: { detail: n.referenceId } });
    }
  }

  private iconOf(type: NotificationType): string {
    switch (type) {
      case 'OrderNotInvoiced':
        return 'pi pi-file-excel text-accent-error';
      case 'AutoInvoicingHalted':
        return 'pi pi-pause-circle text-accent-warn';
      default:
        return 'pi pi-arrow-right-arrow-left text-accent-primary';
    }
  }

  private detailOf(type: NotificationType, payload: NotificationPayload): string | null {
    if (!INVOICING_NOTIFICATIONS.has(type)) return null;
    if (type === 'OrderNotInvoiced') return payload.orderNumber ? `#${payload.orderNumber}` : null;
    return payload.reason ? this.t(`notification.halt.${payload.reason}`) : null;
  }
}
