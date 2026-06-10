import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { AuthManager, ImpersonationManager } from '@core/auth';
import { SubscriptionBanner } from '@core/components/subscription-banner/subscription-banner';
import { SubscriptionNotifications } from '@core/components/subscription-notifications/subscription-notifications';
import { injectT } from '@core/i18n';
import {
  ErrorStore,
  NavigationStore,
  SessionStore,
  SubscriptionStore,
  TransferAlertsStore,
} from '@core/state';
import { NotificationBell } from '@shared/components/notification-bell/notification-bell';
import { MenuItem } from 'primeng/api';
import { AvatarModule } from 'primeng/avatar';
import { ButtonModule } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { MenuModule } from 'primeng/menu';
import { Ripple } from 'primeng/ripple';
import { TooltipModule } from 'primeng/tooltip';
import { filter } from 'rxjs';
import { DesktopNavMenu } from './desktop-nav-menu';
import { getMenuItems, NavMenuItem } from './menu-items';
import { MobileNavMenu } from './mobile-nav-menu';

/**
 * AppShellComponent — Root layout for all authenticated routes.
 *
 * Layout structure:
 * ┌─────────────────────────────────────────────────┐
 * │  Topbar (h-16, glass, hidden in compact mode)   │
 * ├──────────────┬──────────────────────────────────┤
 * │              │                                  │
 * │    Sidebar   │        <router-outlet>           │
 * │  (w-64/w-16) │                                  │
 * │              │                                  │
 * └──────────────┴──────────────────────────────────┘
 *
 * Responsive behaviour:
 * - Desktop (≥1024px): Fixed sidebar, topbar starts at sidebar edge
 * - Mobile  (<1024px): Full-width topbar with hamburger, sidebar = PrimeNG Drawer overlay
 *
 * Compact mode (desktop only):
 * - Topbar is hidden; sidebar gains a logo header + user profile row in footer
 * - Toggle lives in the user profile dropdown menu (profile → "Hide navigation bar")
 */
@Component({
  selector: 'app-shell',
  imports: [
    RouterOutlet,
    RouterLink,
    AvatarModule,
    DrawerModule,
    ButtonModule,
    MenuModule,
    Ripple,
    SubscriptionNotifications,
    SubscriptionBanner,
    TooltipModule,
    MobileNavMenu,
    DesktopNavMenu,
    NotificationBell,
  ],
  templateUrl: './app-shell.html',
  styleUrl: './app-shell.css',
})
export class AppShell {
  protected readonly sessionStore = inject(SessionStore);
  protected readonly impersonationService = inject(ImpersonationManager);
  protected readonly t = injectT();
  private readonly subscriptionStore = inject(SubscriptionStore);
  private readonly authService = inject(AuthManager);
  private readonly router = inject(Router);
  private readonly navStore = inject(NavigationStore);
  private readonly errorStore = inject(ErrorStore);
  /** Drives the Transfers menu badge (pending approvals awaiting this user). */
  protected readonly transferAlerts = inject(TransferAlertsStore);

  // ── Layout signals (forwarded from NavigationStore for template access) ──────

  /** true when viewport < 1024 px. Drives mobile vs desktop layout branches. */
  readonly isMobile = this.navStore.isMobile;

  /** Desktop sidebar icon-only mode (w-16). */
  readonly sidebarCollapsed = this.navStore.sidebarCollapsed;

  /** Mobile drawer open/closed. Two-way bound to <p-drawer [(visible)]>. */
  readonly drawerVisible = this.navStore.drawerVisible;

  /**
   * Whether the topbar should be hidden.
   * Forced to false on mobile — compact mode is desktop-only.
   */
  readonly topbarHidden = computed(() => !this.isMobile() && this.navStore.topbarHidden());

  // ── User signals ─────────────────────────────────────────────────────────────

  readonly user = this.sessionStore.user;
  readonly userInitials = this.sessionStore.userInitials;

  /** Full name of the SuperAdmin who initiated the impersonation, or null when not impersonating. */
  readonly impersonatorName = computed(() => this.sessionStore.user()?.impersonatorName ?? null);

  // ── Derived presentation signals ─────────────────────────────────────────────

  /**
   * Controls the `rotate-180` class on the desktop sidebar toggle chevron (pi-chevron-left).
   * Rotates to point right (→) when collapsed, left (←) when expanded.
   */
  readonly toggleRotation = computed(() => this.sidebarCollapsed());

  /**
   * Navigation menu badges — maps routerLink → count.
   * To add a badge to any menu item, add its routerLink key here.
   * getMenuItems() reads this map generically; no changes needed there.
   */
  private readonly menuBadges = computed<Record<string, number>>(() => ({
    transfers: this.transferAlerts.pendingCount(),
  }));

  /**
   * Navigation menu tree — recomputed when session/subscription state or any
   * badge count changes.
   */
  readonly menuItems = computed(() =>
    getMenuItems(this.sessionStore, this.subscriptionStore, this.t, this.menuBadges()),
  );

  /**
   * Tracks which parent nav items are expanded in the sidebar.
   * Uses a Set<key> so toggling is O(1) and Angular change detection only fires
   * when the entire Set reference changes (immutable update pattern).
   */
  readonly expandedItems = signal<Set<string>>(new Set());

  /**
   * PrimeNG MenuItem[] for the user profile dropdown (topbar + sidebar footer).
   * Reactively rebuilt whenever locale, mobile state, or topbarHidden changes.
   * — Desktop only: includes the Hide/Show navbar toggle item.
   */
  readonly userMenuItems = computed<MenuItem[]>(() => {
    const items: MenuItem[] = [
      {
        label: this.t('nav.profile'),
        icon: 'pi pi-user',
        command: () => void this.router.navigate(['/profile']),
      },
      { separator: true },
    ];

    // Navbar toggle only makes sense on desktop
    if (!this.isMobile()) {
      items.push(
        {
          label: this.navStore.topbarHidden() ? this.t('app.showNavbar') : this.t('app.hideNavbar'),
          icon: this.navStore.topbarHidden() ? 'pi pi-window-maximize' : 'pi pi-window-minimize',
          command: () => this.navStore.toggleTopbar(),
        },
        { separator: true },
      );
    }

    items.push({
      label: this.t('auth.logout'),
      icon: 'pi pi-sign-out',
      command: () => this.logout(),
    });

    return items;
  });

  /**
   * Exit impersonation and return to SuperAdmin session
   */
  exitImpersonation(): void {
    this.impersonationService.exitImpersonation();
  }

  constructor() {
    // Auto-expand the correct parent menu item when navigating directly to a child
    // route (e.g. deep-link or browser refresh).
    // takeUntilDestroyed() (no arg) resolves DestroyRef from the current injection
    // context — safe here because constructor runs inside the injection context.
    this.router.events
      .pipe(
        filter((event): event is NavigationEnd => event instanceof NavigationEnd),
        takeUntilDestroyed(),
      )
      .subscribe((event: NavigationEnd) => {
        this.expandParentForActiveRoute(event.urlAfterRedirects);
        // Close mobile drawer on any navigation (covers logo click via routerLink)
        if (this.isMobile()) {
          this.navStore.drawerVisible.set(false);
        }
      });

    // Also run once on initial load so the active parent is pre-expanded.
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
