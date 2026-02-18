import { DestroyRef, inject, Injectable, OnDestroy, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { distinctUntilChanged, filter } from 'rxjs';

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
 *
 * SSR-safe: matchMedia is only accessed in browser context
 * Memory-safe: Cleans up media query listener on destroy
 */
@Injectable({ providedIn: 'root' })
export class NavigationStore implements OnDestroy {
  private readonly destroyRef = inject(DestroyRef);

  // Mobile breakpoint media query (initialized in constructor for SSR safety)
  private readonly mediaQuery?: MediaQueryList;

  // Store listener reference for cleanup
  private readonly mediaQueryListener = () => this.updateMobileState();

  // Mobile detection using native matchMedia API
  readonly isMobile = signal(false);

  // Sidebar collapsed state (desktop only: icon-only mode)
  readonly sidebarCollapsed = signal(false);

  // Sidebar visible state (mobile: drawer open/closed, desktop: always false)
  readonly drawerVisible = signal(false);

  constructor() {
    // SSR-safe: Only initialize matchMedia in browser context
    if (globalThis.window !== undefined) {
      this.mediaQuery = globalThis.window.matchMedia('(max-width: 1023px)');

      // Initialize mobile detection
      this.updateMobileState();

      // Listen to viewport changes using native matchMedia
      this.mediaQuery.addEventListener('change', this.mediaQueryListener);
    }

    // Auto-close mobile drawer when switching to desktop (signal → signal sync)
    toObservable(this.isMobile)
      .pipe(
        distinctUntilChanged(),
        filter((isMobile) => !isMobile),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe(() => {
        this.drawerVisible.set(false);
      });
  }

  /**
   * Cleanup: Remove media query listener to prevent memory leak
   */
  ngOnDestroy(): void {
    if (this.mediaQuery) {
      this.mediaQuery.removeEventListener('change', this.mediaQueryListener);
    }
  }

  /**
   * Update mobile state from current viewport
   * SSR-safe: Only runs if mediaQuery is available
   */
  private updateMobileState(): void {
    if (this.mediaQuery) {
      this.isMobile.set(this.mediaQuery.matches);
    }
  }

  /**
   * Toggle sidebar (mobile: open/close drawer, desktop: collapse/expand)
   */
  toggleSidebar(): void {
    if (this.isMobile()) {
      this.drawerVisible.update((v) => !v);
    } else {
      this.sidebarCollapsed.update((v) => !v);
    }
  }
}
