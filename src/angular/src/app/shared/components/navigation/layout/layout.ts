import { Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { NavStore } from '../nav.store';
import { NavSidebarComponent } from '../nav-sidebar/nav-sidebar';

/**
 * Layout Component - Main wrapper for authenticated routes
 *
 * Simplified approach:
 * - Single NavSidebar component for both desktop and mobile
 * - Desktop: Fixed left sidebar
 * - Mobile: Drawer overlay
 * - NavStore uses native matchMedia API for responsive detection
 */
@Component({
  selector: 'app-layout',
  imports: [RouterOutlet, NavSidebarComponent],
  templateUrl: './layout.html',
  styleUrl: './layout.css',
})
export class LayoutComponent {
  private readonly navStore = inject(NavStore);

  // Expose signals to template
  readonly isMobile = this.navStore.isMobile;
  readonly sidebarCollapsed = this.navStore.sidebarCollapsed;
}
