import { CommonModule } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { SubscriptionStore } from '@core/state';
import { ButtonModule } from 'primeng/button';
import { MessageModule } from 'primeng/message';
import { OverlayBadge } from 'primeng/overlaybadge';
import { Popover } from 'primeng/popover';
import { TagModule } from 'primeng/tag';

/**
 * Subscription Notifications - Bell icon with subscription alerts
 *
 * Purpose:
 * - Display subscription status notifications for TenantAdmin users ONLY
 * - Show warning when payment is overdue or subscription is about to expire
 * - Show error when subscription is suspended or inactive
 *
 * Design:
 * - ONLY for TenantAdmin (not for SuperAdmin)
 * - Uses SubscriptionStore (already populated by middleware headers)
 * - No backend requests (zero network overhead)
 * - Component visibility controlled by parent (app.html)
 */
@Component({
  selector: 'app-subscription-notifications',
  imports: [CommonModule, OverlayBadge, Popover, TagModule, ButtonModule, MessageModule],
  templateUrl: './subscription-notifications.html',
})
export class SubscriptionNotificationsComponent {
  readonly subscriptionStore = inject(SubscriptionStore);

  // Computed: Show notification badge if there's a problem
  readonly hasNotification = computed(() => {
    const status = this.subscriptionStore.showPaymentBanner();
    return status; // Overdue or Suspended
  });

  // Computed: Notification message (from store)
  readonly notificationMessage = this.subscriptionStore.bannerMessage;

  // Computed: Badge count (1 if there's a notification, 0 otherwise)
  readonly notificationCount = computed(() => (this.hasNotification() ? 1 : 0));
}
