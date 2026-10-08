import { Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { UpcomingDatesCard } from '@features/counterparties/upcoming-dates-card/upcoming-dates-card';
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

  /**
   * `?day=2026-10-03` — the day the owner's report is read as of, bound off the address bar by the
   * router. Held here only to be handed on: this component is the route, and the dashboard it defers
   * is not. Unread for every other role, whose home has no day.
   */
  readonly day = input<string>();

  readonly quickActions = computed<QuickAction[]>(() =>
    // Flatten the sidebar tree (sections run together; a group contributes its children, a leaf
    // itself), then keep only the rows that actually go somewhere other than this page.
    // `children?.length ? … : [item]` rather than `children ?? [item]`: the latter would drop a
    // group that has an empty `children`.
    //
    // `unavailable` is what excludes a module the plan does not include. The sidebar renders those
    // rows dimmed, with a lock and the reason on them; a tile carries none of that, so an included
    // one would be an ordinary card that navigates straight into a "module not enabled" error.
    getMenuItems(this.sessionStore, this.subscriptionStore, this.t)
      .flat()
      .flatMap((item) => (item.children?.length ? item.children : [item]))
      .filter((item) => !item.unavailable && item.routerLink && item.routerLink !== '/home')
      .map((item) => ({
        label: item.label,
        description: item.description ?? '',
        icon: item.icon,
        route: item.routerLink!,
      })),
  );
}
