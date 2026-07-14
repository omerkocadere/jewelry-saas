import { ApplicationRef, DestroyRef, inject, Injectable, signal } from '@angular/core';

/**
 * NavigationStore — shared state for the app layout, built with signals.
 *
 * Holds everything that decides how navigation looks:
 * - Are we on mobile or desktop? (breakpoint: 1024px)
 * - Is the desktop sidebar collapsed (icon-only) or expanded?
 * - Is the mobile drawer open or closed?
 * - Compact mode: is the topbar hidden? (desktop only, saved in localStorage)
 *
 * Provided at root, so AppShellComponent and any child component read the
 * same signals without passing them down through inputs.
 *
 * Browser APIs (matchMedia, localStorage) are guarded with
 * `globalThis.window !== undefined` in case this code runs where there is
 * no window yet (e.g. during SSR module evaluation).
 */
@Injectable({ providedIn: 'root' })
export class NavigationStore {
  private readonly destroyRef = inject(DestroyRef);
  private readonly appRef = inject(ApplicationRef);

  // Kept as a field so we can pass the same function reference to removeEventListener.
  private readonly mediaQueryListener = () => this.updateMobileState();

  // Created in the constructor, not here, so we don't touch `window` before it exists.
  private readonly mediaQuery?: MediaQueryList;

  /** True when the viewport is narrower than 1024px (Tailwind's `lg` breakpoint). */
  readonly isMobile = signal(false);

  /**
   * Desktop sidebar state.
   * - false → full width (w-64), labels visible
   * - true  → icon-only (w-16), labels hidden
   * Ignored on mobile — the drawer is used instead.
   */
  readonly sidebarCollapsed = signal(false);

  /**
   * Mobile drawer open/closed.
   * Always false on desktop. Set to true when the user taps the hamburger button.
   */
  readonly drawerVisible = signal(false);

  /**
   * Compact mode: hides the horizontal topbar to save vertical space.
   * Desktop only — AppShellComponent checks `!isMobile()` before using this.
   * Saved to localStorage as `ks-layout-compact` so it survives a page refresh.
   * Defaults to true (sidebar-first layout), so a cleared cache still looks the same.
   */
  readonly topbarHidden = signal(
    globalThis.window === undefined
      ? true
      : (localStorage.getItem('ks-layout-compact') ?? 'true') === 'true',
  );

  constructor() {
    // Only touch matchMedia in the browser, not during SSR.
    if (globalThis.window !== undefined) {
      this.mediaQuery = globalThis.window.matchMedia('(max-width: 1023px)');

      // Set the initial mobile/desktop state.
      this.updateMobileState();

      // Watch for viewport changes, and clean up when the app is destroyed.
      this.mediaQuery.addEventListener('change', this.mediaQueryListener);
      this.destroyRef.onDestroy(() =>
        this.mediaQuery?.removeEventListener('change', this.mediaQueryListener),
      );
    }
  }

  /**
   * Checks matchMedia and updates `isMobile`. Also closes the mobile drawer
   * when we switch to desktop. This is done here as a plain function call
   * (not inside an effect()) because updating one signal from inside another
   * signal's reactive context can cause update loops — Angular's docs warn
   * against this.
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
   * Main navigation toggle button. What it does depends on the current mode:
   * - Mobile: opens/closes the drawer.
   * - Desktop: collapses/expands the sidebar (icon-only ↔ full width).
   *
   * On desktop, collapsing the sidebar also flips the footer row between a
   * horizontal and a vertical layout. A normal CSS `transition` can't animate
   * that (flex-direction isn't animatable), so we wrap the state change in a
   * View Transition instead — the browser takes a snapshot before and after
   * and cross-fades between them. We feature-detect it since not all browsers
   * support it yet.
   *
   * The update callback is async and awaits `ApplicationRef.whenStable()`: this
   * app is zoneless, so a signal write only *schedules* change detection — the
   * DOM is not updated synchronously. Without awaiting the render, the browser
   * would capture the "after" snapshot before the layout actually changed and
   * cross-fade two identical frames (no visible animation, then an abrupt snap).
   */
  toggleSidebar(): void {
    if (this.isMobile()) {
      this.drawerVisible.update((v) => !v);
      return;
    }

    if (typeof document.startViewTransition !== 'function') {
      this.sidebarCollapsed.update((v) => !v);
      return;
    }

    // If the user toggles again before the animation finishes, the browser
    // cancels the first transition and its `finished` promise rejects. That's
    // expected, not an error, so we just ignore it here.
    document
      .startViewTransition(async () => {
        this.sidebarCollapsed.update((v) => !v);
        await this.appRef.whenStable();
      })
      .finished.catch(() => undefined);
  }

  /**
   * Toggles compact mode (shows/hides the topbar).
   * Only makes sense on desktop — the caller must check `!isMobile()` first.
   * Saves the new value to localStorage so it survives a refresh.
   */
  toggleTopbar(): void {
    const newValue = !this.topbarHidden();
    this.topbarHidden.set(newValue);
    if (globalThis.window !== undefined) {
      localStorage.setItem('ks-layout-compact', String(newValue));
    }
  }
}
