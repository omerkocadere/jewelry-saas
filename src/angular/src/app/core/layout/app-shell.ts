import { Component, inject, computed } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { CommonModule } from '@angular/common';
import { DrawerModule } from 'primeng/drawer';
import { ButtonModule } from 'primeng/button';
import { SessionStore } from '../state';
import { AuthService } from '../auth/auth.service';
import { NavigationStore } from '../state';
import { getMenuItems, getUserRoleBadge } from '../../shared/constants/menu-items';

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

  // Expose signals
  readonly isMobile = this.navStore.isMobile;
  readonly sidebarCollapsed = this.navStore.sidebarCollapsed;
  readonly sidebarVisible = this.navStore.sidebarVisible;

  // Direct user signal access
  readonly user = this.sessionStore.user;
  readonly userInitials = this.sessionStore.userInitials;
  readonly roleBadge = computed(() => getUserRoleBadge(this.sessionStore));

  // Toggle button rotation
  readonly toggleRotation = computed(() =>
    this.isMobile() ? !this.sidebarVisible() : this.sidebarCollapsed()
  );

  // Menu items
  readonly menuItems = computed(() => getMenuItems(this.sessionStore));

  /**
   * Toggle sidebar
   */
  toggleSidebar(): void {
    this.navStore.toggleSidebar();
  }

  /**
   * Navigate to a route and auto-close mobile drawer
   */
  navigate(route: string): void {
    this.router.navigate([route]);
    if (this.isMobile()) {
      this.navStore.sidebarVisible.set(false);
    }
  }

  /**
   * Logout
   */
  logout(): void {
    this.authService.logout();
  }
}
