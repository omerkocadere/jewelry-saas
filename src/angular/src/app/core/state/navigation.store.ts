import { DestroyRef, inject, Injectable, signal } from '@angular/core';

/**
 * NavigationStore — Signal-based shared state for responsive layout.
 *
 * Single source of truth for all navigation UI decisions:
 * - Mobile vs desktop breakpoint (< 1024px)
 * - Sidebar collapsed (icon-only) vs expanded (desktop)
 * - Mobile drawer open / closed
 * - Compact mode: topbar hidden (desktop only, persisted to localStorage)
 *
 * Provided at root so AppShellComponent and any child component can read
 * the same signals without prop-drilling.
 *
 * Browser-only APIs (matchMedia, localStorage) are guarded with
 * `globalThis.window !== undefined` for environments where window may not
 * exist at module evaluation time.
 */
@Injectable({ providedIn: 'root' })
export class NavigationStore {
  private readonly destroyRef = inject(DestroyRef);

  // Kept as field so the exact function reference can be passed to removeEventListener.
  private readonly mediaQueryListener = () => this.updateMobileState();

  // Initialized lazily in constructor to avoid accessing window at field-init time.
  private readonly mediaQuery?: MediaQueryList;

  /** true when viewport width < 1024 px (Tailwind `lg` breakpoint). */
  readonly isMobile = signal(false);

  /**
   * Desktop sidebar state.
   * - false → full-width (w-64), labels visible
   * - true  → icon-only  (w-16), labels hidden
   * Has no effect when isMobile() is true (drawer is used instead).
   */
  readonly sidebarCollapsed = signal(false);

  /**
   * Mobile drawer open/closed.
   * Always false on desktop; set to true when user taps the hamburger.
   */
  readonly drawerVisible = signal(false);

  /**
   * Compact mode: hide the horizontal topbar to reclaim vertical space.
   * Desktop-only — AppShellComponent gates this with `!isMobile()`.
   * Persisted to localStorage under `ks-layout-compact` so the preference
   * survives page refreshes. Default is true (sidebar-first layout); cache
   * clears reset to the same default so the user never sees an unexpected state.
   */
  readonly topbarHidden = signal(
    globalThis.window === undefined
      ? true
      : (localStorage.getItem('ks-layout-compact') ?? 'true') === 'true',
  );

  constructor() {
    // SSR-safe: Only initialize matchMedia in browser context
    if (globalThis.window !== undefined) {
      this.mediaQuery = globalThis.window.matchMedia('(max-width: 1023px)');

      // Initialize mobile detection
      this.updateMobileState();

      // Listen to viewport changes; clean up on app destroy via DestroyRef
      this.mediaQuery.addEventListener('change', this.mediaQueryListener);
      this.destroyRef.onDestroy(() =>
        this.mediaQuery?.removeEventListener('change', this.mediaQueryListener),
      );
    }
  }

  /** Reads current matchMedia state and updates the `isMobile` signal.
   * Also closes the mobile drawer when switching to desktop — done here
   * (imperatively) rather than in an effect() to avoid signal-to-signal
   * propagation inside a reactive context, which Angular docs explicitly warn
   * against (ExpressionChangedAfterItHasBeenChecked / circular update risk).
   */
  private updateMobileState(): void {
    if (this.mediaQuery) {
      const newIsMobile = this.mediaQuery.matches;
      this.isMobile.set(newIsMobile);
      if (!newIsMobile) {
        this.drawerVisible.set(false);
      }
    }
  }

  /**
   * Primary navigation toggle — behavior depends on current mode:
   * - Mobile: opens/closes the drawer overlay
   * - Desktop: collapses/expands the sidebar (icon-only ↔ full-width)
   */
  toggleSidebar(): void {
    if (this.isMobile()) {
      this.drawerVisible.update((v) => !v);
    } else {
      this.sidebarCollapsed.update((v) => !v);
    }
  }

  /**
   * Toggle compact mode (hide/show topbar).
   * Only meaningful when isMobile() is false; caller is responsible for the guard.
   * Persists the new value to localStorage so it survives refresh.
   */
  toggleTopbar(): void {
    const newValue = !this.topbarHidden();
    this.topbarHidden.set(newValue);
    if (globalThis.window !== undefined) {
      localStorage.setItem('ks-layout-compact', String(newValue));
    }
  }
}
