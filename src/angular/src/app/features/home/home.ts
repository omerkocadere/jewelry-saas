import { Component, computed, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '@core/auth/auth.service';
import { SessionStore, SubscriptionStore } from '@core/state';
import { getMenuItems } from '@core/layout/menu-items';

export interface QuickAction {
  label: string;
  description: string;
  icon: string;
  route: string;
}

/**
 * Home page for authenticated users.
 * Quick-access dashboard derived directly from the sidebar menu items
 * to keep routes, icons, and descriptions in sync (DRY).
 */
@Component({
  selector: 'app-home',
  standalone: true,
  imports: [RouterLink],
  templateUrl: './home.html',
})
export class Home {
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);
  private readonly subscriptionStore = inject(SubscriptionStore);

  readonly greeting = computed(() => {
    const user = this.sessionStore.user();
    return user?.firstName || user?.email?.split('@')[0] || 'Kullanıcı';
  });

  readonly quickActions = computed<QuickAction[]>(() => {
    // Flatten menu items (expand children, skip items without a route or the home link itself)
    const flat = getMenuItems(this.sessionStore, this.subscriptionStore)
      .flatMap((item) => (item.children?.length ? item.children : [item]))
      .filter((item) => item.routerLink && item.routerLink !== '/home');

    return flat.map((item) => ({
      label: item.label,
      description: item.description ?? '',
      icon: item.icon,
      route: item.routerLink!,
    }));
  });

  logout(): void {
    this.authService.logout();
    this.router.navigate(['/login']);
  }
}
