import { Component, inject } from '@angular/core';
import { SessionStore } from '@core/state';
import { PageHeaderComponent } from '@shared/ui';
import { SubscriptionView } from '@shared/components/subscription-view/subscription-view';
import { ButtonModule } from 'primeng/button';

@Component({
  selector: 'app-tenant-subscription',
  imports: [ButtonModule, PageHeaderComponent, SubscriptionView],
  templateUrl: './tenant-subscription.html',
})
export class TenantSubscription {
  readonly sessionStore = inject(SessionStore);
}
