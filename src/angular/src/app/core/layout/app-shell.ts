import { Component, computed, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { injectT } from '@core/i18n';
import { AuthService, ImpersonationService } from '@core/auth';
import { SubscriptionBanner } from '@core/components/subscription-banner/subscription-banner';
import { SubscriptionNotificationsComponent } from '@core/components/subscription-notifications/subscription-notifications';
import { NavigationStore, SessionStore, SubscriptionStore } from '@core/state';
import { ErrorStore } from '@core/ui/error.store';
import { MenuItem } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { MenuModule } from 'primeng/menu';
import { TooltipModule } from 'primeng/tooltip';
import { filter } from 'rxjs';
import { getMenuItems, NavMenuItem } from './menu-items';

/**
 * App Shell Component - Main layout wrapper for authenticated routes
 *
 * Combines navigation (topbar + sidebar) with content area
 * Design: Enterprise SaaS with glass topbar effect
 * - Desktop: Fixed left sidebar with collapse toggle
 * - Mobile: Drawer overlay with hamburger menu
 */
@Component({
  selector: 'app-shell',
  imports: [
    RouterOutlet,
    DrawerModule,
    ButtonModule,
    MenuModule,
    RouterLink,
    RouterLinkActive,
    SubscriptionNotificationsComponent,
    SubscriptionBanner,
    TooltipModule,
  ],
  templateUrl: './app-shell.html',
  styleUrl: './app-shell.css',
})
export class AppShellComponent {
  readonly sessionStore = inject(SessionStore); // Public for template access
  readonly impersonationService = inject(ImpersonationService); // Impersonation state
  protected readonly t = injectT();
  private readonly subscriptionStore = inject(SubscriptionStore);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  private readonly navStore = inject(NavigationStore);
  private readonly errorStore = inject(ErrorStore);

  // Expose signals
  readonly isMobile = this.navStore.isMobile;
  readonly sidebarCollapsed = this.navStore.sidebarCollapsed;
  readonly drawerVisible = this.navStore.drawerVisible;

  // Direct user signal access
  readonly user = this.sessionStore.user;
  readonly userInitials = this.sessionStore.userInitials;

  // Toggle button rotation
  readonly toggleRotation = computed(() =>
    this.isMobile() ? !this.drawerVisible() : this.sidebarCollapsed(),
  );

  // Menu items
  readonly menuItems = computed(() =>
    getMenuItems(this.sessionStore, this.subscriptionStore, this.t),
  );

  // Track expanded state for parent items
  readonly expandedItems = signal<Set<string>>(new Set());

  // User menu items for topbar dropdown
  readonly userMenuItems = computed<MenuItem[]>(() => [
    {
      label: this.t('nav.profile'),
      icon: 'pi pi-user',
      command: () => {
        void this.router.navigate(['/profile']);
      },
    },
    {
      separator: true,
    },
    {
      label: this.t('auth.logout'),
      icon: 'pi pi-sign-out',
      command: () => this.logout(),
    },
  ]);

  /**
   * Exit impersonation and return to SuperAdmin session
   */
  exitImpersonation(): void {
    this.impersonationService.exitImpersonation();
  }

  constructor() {
    // Auto-expand parent menu when navigating to child route
    this.router.events
      .pipe(filter((event): event is NavigationEnd => event instanceof NavigationEnd))
      .subscribe((event: NavigationEnd) => {
        this.expandParentForActiveRoute(event.urlAfterRedirects);
      });

    // Initial expansion on component load
    this.expandParentForActiveRoute(this.router.url);
  }

  /**
   * Expand parent menu item if current route matches any child
   */
  private expandParentForActiveRoute(url: string): void {
    const items = this.menuItems();

    for (const item of items) {
      if (item.children) {
        // Check if any child route matches current URL
        const hasActiveChild = item.children.some(
          (child) => child.routerLink && url.startsWith(child.routerLink),
        );

        if (hasActiveChild) {
          const expanded = this.expandedItems();
          const newExpanded = new Set(expanded);
          newExpanded.add(item.key!);
          this.expandedItems.set(newExpanded);
          break; // Only expand one parent
        }
      }
    }
  }

  /**
   * Toggle sidebar
   */
  toggleSidebar(): void {
    this.navStore.toggleSidebar();
  }

  /**
   * Toggle parent menu item expansion
   */
  toggleMenuItem(item: NavMenuItem): void {
    const expanded = this.expandedItems();
    const newExpanded = new Set(expanded);

    if (newExpanded.has(item.key!)) {
      newExpanded.delete(item.key!);
    } else {
      newExpanded.add(item.key!);
    }

    this.expandedItems.set(newExpanded);
  }

  /**
   * Check if menu item is expanded
   */
  isExpanded(item: NavMenuItem): boolean {
    return this.expandedItems().has(item.key!);
  }

  /**
   * Navigate to a route and auto-close mobile drawer
   */
  navigate(route: string): void {
    this.router.navigate([route]);
    if (this.isMobile()) {
      this.navStore.drawerVisible.set(false);
    }
  }

  /**
   * Logout
   */
  logout(): void {
    this.authService.logout();
    this.errorStore.clearErrors();
  }
}
