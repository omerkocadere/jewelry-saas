import { CommonModule } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { filter } from 'rxjs';
import { getMenuItems, NavMenuItem } from '../../shared/constants/menu-items';
import { AuthService } from '../auth/auth.service';
import { NavigationStore, SessionStore } from '../state';
import { ErrorStore } from '@core/ui/error.store';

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
  imports: [CommonModule, RouterOutlet, DrawerModule, ButtonModule, RouterLink, RouterLinkActive],
  templateUrl: './app-shell.html',
  styleUrl: './app-shell.css',
})
export class AppShellComponent {
  private readonly sessionStore = inject(SessionStore);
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
    this.isMobile() ? !this.drawerVisible() : this.sidebarCollapsed()
  );

  // Menu items
  readonly menuItems = computed(() => getMenuItems(this.sessionStore));

  // Track expanded state for parent items
  readonly expandedItems = signal<Set<string>>(new Set());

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
          (child) => child.routerLink && url.startsWith(child.routerLink)
        );

        if (hasActiveChild) {
          const expanded = this.expandedItems();
          const newExpanded = new Set(expanded);
          newExpanded.add(item.label);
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

    if (newExpanded.has(item.label)) {
      newExpanded.delete(item.label);
    } else {
      newExpanded.add(item.label);
    }

    this.expandedItems.set(newExpanded);
  }

  /**
   * Check if menu item is expanded
   */
  isExpanded(item: NavMenuItem): boolean {
    return this.expandedItems().has(item.label);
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
