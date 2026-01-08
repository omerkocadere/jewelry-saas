import { Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { SubscriptionStore } from '@core/state/subscription.store';
import { ButtonModule } from 'primeng/button';
import { MessageModule } from 'primeng/message';

/**
 * Subscription Banner Component
 *
 * Displays a global banner when the user's subscription is in a warning state:
 * - Overdue: Payment is late, warning the user about potential suspension
 * - Suspended: Account is in read-only mode, urging immediate payment
 *
 * The banner severity and message are computed from the SubscriptionStore.
 * Clicking "Ödeme Yap" navigates to the payment page.
 */
@Component({
  selector: 'app-subscription-banner',
  imports: [MessageModule, ButtonModule],
  templateUrl: './subscription-banner.html',
})
export class SubscriptionBanner {
  readonly store = inject(SubscriptionStore);
  private readonly router = inject(Router);

  goToPayment(): void {
    this.router.navigate(['/subscription/payment']);
  }
}
