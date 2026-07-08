import { DatePipe } from '@angular/common';
import { Component, computed, inject, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { NotificationDto } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { NotificationManager } from '@core/services/notification-manager';
import { SessionStore, SubscriptionStore } from '@core/state';
import { ButtonModule } from 'primeng/button';
import { MessageModule } from 'primeng/message';
import { Popover } from 'primeng/popover';
import { TooltipModule } from 'primeng/tooltip';

/** Shape of the (enriched) JSON payload carried by transfer notifications. */
interface TransferNotificationPayload {
  sourceStoreName?: string;
  targetStoreName?: string;
  productCount?: number;
  /** Requester (created) or reviewer (approved/rejected) full name. */
  actorName?: string;
}

/** Merged notification bell — combines the old separate subscription-status bell and transfer-feed bell
 *  into one icon/popover. Subscription section (TenantAdmin only) renders above the transfer list. */
@Component({
  selector: 'app-notification-bell',
  imports: [ButtonModule, Popover, TooltipModule, DatePipe, MessageModule],
  templateUrl: './notification-bell.html',
})
export class NotificationBell {
  readonly notificationManager = inject(NotificationManager);
  readonly subscriptionStore = inject(SubscriptionStore);
  private readonly sessionStore = inject(SessionStore);
  private readonly router = inject(Router);
  protected readonly t = injectT();

  private readonly popover = viewChild.required<Popover>('op');

  /** Subscription section shows only for TenantAdmin with an active warning. */
  readonly showSubscriptionSection = computed(
    () => this.sessionStore.isTenantAdmin() && this.subscriptionStore.showNotification(),
  );

  /** Dot shows for unread transfers OR an active subscription warning — must not hide the latter
   *  just because unreadCount() is 0. */
  readonly hasAlert = computed(
    () => this.notificationManager.unreadCount() > 0 || this.showSubscriptionSection(),
  );

  /** Subscription severity outranks the default unread-transfers red when it applies. */
  readonly dotColorClass = computed(() => {
    if (!this.showSubscriptionSection()) return 'bg-red-600';
    switch (this.subscriptionStore.subsSeverity().severity) {
      case 'danger':
        return 'bg-red-600';
      case 'warn':
        return 'bg-orange-500';
      default:
        return 'bg-blue-500';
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

  /** Marks the notification read and opens the related transfer's detail dialog. */
  openTransfer(n: NotificationDto): void {
    this.notificationManager.markOneRead(n.id);
    this.popover().hide();
    // The lazy transfers route reads ?detail= and opens its detail dialog — works from any page.
    void this.router.navigate(['/transfers'], { queryParams: { detail: n.referenceId } });
  }

  /** Parses the notification's JSON payload; returns an empty object for malformed/legacy rows. */
  parsePayload(n: NotificationDto): TransferNotificationPayload {
    try {
      return JSON.parse(n.payload) as TransferNotificationPayload;
    } catch {
      return {};
    }
  }
}
