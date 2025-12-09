import { Component, inject, computed } from '@angular/core';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
import { CommonModule } from '@angular/common';
import { DrawerModule } from 'primeng/drawer';
import { ButtonModule } from 'primeng/button';
import { SessionStore } from '../../../../core/auth/session.store';
import { AuthService } from '../../../../core/auth/auth.service';
import { NavStore } from '../nav.store';
import { getMenuItems, getUserRoleBadge } from '../../../constants/menu-items';

/**
 * NavSidebar Component - Unified sidebar for desktop and mobile
 *
 * Design matching screenshot:
 * - Dark sidebar on left
 * - Vertical menu items with icons (MODEL-DRIVEN via factory)
 * - User profile at top
 * - Logout at bottom
 * - Desktop: Always visible, can collapse to icon-only
 * - Mobile: Drawer overlay
 */
@Component({
  selector: 'app-nav-sidebar',
  imports: [CommonModule, DrawerModule, ButtonModule, RouterLink, RouterLinkActive],
  templateUrl: './nav-sidebar.html',
})
export class NavSidebarComponent {
  private readonly sessionStore = inject(SessionStore);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  private readonly navStore = inject(NavStore);

  // Expose signals
  readonly isMobile = this.navStore.isMobile;
  readonly sidebarCollapsed = this.navStore.sidebarCollapsed;
  readonly sidebarVisible = this.navStore.sidebarVisible; // Direct signal exposure

  // User display info
  readonly userFullName = this.sessionStore.fullName;
  readonly userEmail = this.sessionStore.email;
  readonly roleBadge = computed(() => getUserRoleBadge(this.sessionStore));

  // Toggle button rotation (mobile: drawer closed = rotate, desktop: sidebar collapsed = rotate)
  readonly toggleRotation = computed(() =>
    this.isMobile() ? !this.sidebarVisible() : this.sidebarCollapsed()
  );

  // Menu items (returns array with label, icon, routerLink)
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
   * Get user initials for avatar
   */
  getUserInitials(): string {
    const name = this.userFullName();
    if (name) {
      const parts = name.trim().split(' ');
      if (parts.length >= 2) {
        return (parts[0][0] + (parts.at(-1)?.[0] || '')).toUpperCase();
      }
      return parts[0].substring(0, 2).toUpperCase();
    }
    const email = this.userEmail();
    return email ? email.substring(0, 2).toUpperCase() : 'U';
  }

  /**
   * Logout
   */
  logout(): void {
    this.authService.logout();
  }
}
