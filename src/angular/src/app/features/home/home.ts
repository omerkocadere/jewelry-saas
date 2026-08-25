import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UpcomingDatesCard } from '@features/customers/upcoming-dates-card/upcoming-dates-card';
import { TenantDashboard } from '@features/dashboard/tenant-dashboard';
import { Ripple } from 'primeng/ripple';
import { injectT } from '@core/i18n';
import { getMenuItems } from '@core/layout/menu-items';
import { SessionStore, SubscriptionStore } from '@core/state';

export interface QuickAction {
  label: string;
  description: string;
  icon: string;
  route: string;
}

/**
 * The landing page every authenticated user reaches, and the only one — `''` and `**` both resolve
 * here, and every guard that refuses a route sends the user back to it.
 *
 * It is a role branch, not a page: a TenantAdmin gets {@link TenantDashboard}, everyone else gets
 * the quick-access tiles derived from the sidebar menu so routes, icons and descriptions cannot
 * drift apart. The dashboard is deferred rather than imported eagerly — see the template.
 */
@Component({
  selector: 'app-home',
  imports: [RouterLink, Ripple, TenantDashboard, UpcomingDatesCard],
  templateUrl: './home.html',
})
export class Home {
  private readonly sessionStore = inject(SessionStore);
  private readonly subscriptionStore = inject(SubscriptionStore);
  protected readonly t = injectT();

  /** Aliased, not wrapped: it is already a signal on the store. */
  protected readonly isTenantAdmin = this.sessionStore.isTenantAdmin;

  readonly quickActions = computed<QuickAction[]>(() => {
    // Flatten menu items (expand children, skip items without a route or the home link itself)
    const flat = getMenuItems(this.sessionStore, this.subscriptionStore, this.t)
      .flatMap((item) => (item.children?.length ? item.children : [item]))
      .filter((item) => item.routerLink && item.routerLink !== '/home');

    return flat.map((item) => ({
      label: item.label,
      description: item.description ?? '',
      icon: item.icon,
      route: item.routerLink!,
    }));
  });
}
