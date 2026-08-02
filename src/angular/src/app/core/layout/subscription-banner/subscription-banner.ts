import { Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { injectT } from '@core/i18n';
import { SubscriptionStore } from '@core/state/subscription.store';
import { SubscriptionAlert } from '../subscription-alert';
// The declarables themselves, not their NgModules: this component renders inside AppShell, so
// anything the modules re-export would ride along in the eager bundle unused.
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';

/**
 * Subscription Banner Component
 *
 * Displays a global banner when the user's subscription is in a warning state:
 * - Overdue: Payment is late, warning the user about potential suspension
 * - Suspended: Account is in read-only mode, urging immediate payment
 *
 * The banner severity and message are computed from the SubscriptionStore.
 * Its call to action navigates to the payment page.
 */
@Component({
  selector: 'app-subscription-banner',
  imports: [Message, ButtonDirective],
  templateUrl: './subscription-banner.html',
})
export class SubscriptionBanner {
  protected readonly store = inject(SubscriptionStore);
  /** Severity and copy — shared with NotificationBell so the two can't describe the same state
   *  differently. */
  protected readonly alert = inject(SubscriptionAlert);
  protected readonly t = injectT();

  private readonly router = inject(Router);

  protected goToPayment(): void {
    // `void`: the navigation promise has no failure this component can act on, and leaving it
    // floating is what `no-floating-promises` flags.
    void this.router.navigate(['/payment']);
  }
}
