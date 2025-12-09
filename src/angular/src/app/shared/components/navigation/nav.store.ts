import { effect, Injectable, signal } from '@angular/core';

/**
 * Navigation Store - Signal-based shared state for responsive navigation
 *
 * Simple responsive detection using window.matchMedia() API
 * No dependencies needed - native browser API
 *
 * Manages:
 * - Mobile detection (< 1024px)
 * - Sidebar visibility state (desktop: always visible, mobile: drawer overlay)
 * - Collapsed mode (desktop: icon-only sidebar)
 */
@Injectable({ providedIn: 'root' })
export class NavStore {
  // Mobile breakpoint media query (reused across methods)
  private readonly mediaQuery = globalThis.matchMedia('(max-width: 1023px)');

  // Mobile detection using native matchMedia API
  readonly isMobile = signal(false);

  // Sidebar collapsed state (desktop only: icon-only mode)
  readonly sidebarCollapsed = signal(false);

  // Sidebar visible state (mobile: drawer open/closed, desktop: always true)
  readonly sidebarVisible = signal(false);

  constructor() {
    // Initialize mobile detection
    this.updateMobileState();

    // Listen to viewport changes using native matchMedia
    this.mediaQuery.addEventListener('change', () => this.updateMobileState());

    // Auto-close mobile drawer when switching to desktop
    effect(() => {
      if (!this.isMobile()) {
        this.sidebarVisible.set(true);
      }
    });
  }

  /**
   * Update mobile state from current viewport
   */
  private updateMobileState(): void {
    this.isMobile.set(this.mediaQuery.matches);
  }

  /**
   * Toggle sidebar (mobile: open/close drawer, desktop: collapse/expand)
   */
  toggleSidebar(): void {
    if (this.isMobile()) {
      this.sidebarVisible.update((v) => !v);
    } else {
      this.sidebarCollapsed.update((v) => !v);
    }
  }
}
