import { signal, Service } from '@angular/core';
import { injectLocalStorage } from '@core/utils/local-storage';
import { mediaQuerySignal } from '@core/utils/media-query.signal';

/** Persists compact mode across refreshes. */
const COMPACT_MODE_KEY = 'ks-layout-compact';

/**
 * Below this we swap the desktop sidebar for the mobile drawer.
 *
 * Tailwind's `md`, not `lg`: at `lg` a 1000px-wide window — an ordinary half-screen laptop split —
 * still got the phone layout, which hides the nav behind a tap even though there is room for the
 * rail. 768px leaves 544px of content beside the 224px rail, and the rail collapses to 58px when
 * that is not enough, so the drawer is only needed on genuinely narrow screens.
 */
const MOBILE_QUERY = '(max-width: 767px)';

/**
 * NavigationStore — the layout facts more than one feature needs, built with signals.
 *
 * Holds exactly two things:
 * - Are we on mobile or desktop? (breakpoint: 768px) — also read by FilterPanel
 * - Compact mode: is the topbar hidden? (desktop only, saved in localStorage) — also read by
 *   AI Studio, which sizes its canvas against it
 *
 * The mobile drawer deliberately does *not* live here — it is transient view state, and parked at
 * root it outlived the shell that rendered it (logging out from inside the drawer left it open over
 * the next session's /home). It is AppShell's own signal, and dies with it.
 *
 * `sidebarCollapsed` stays, even though only AppShell reads it: lifetime decides scope, not
 * readership. `/kiosk`, `/login` and the public short-code routes sit outside the shell's route
 * group, so the shell is destroyed on the way there — and a rail the user deliberately collapsed
 * must still be collapsed when they come back, exactly like `topbarHidden`.
 */
@Service()
export class NavigationStore {
  private readonly storage = injectLocalStorage();

  /** True when the viewport is narrower than 768px (Tailwind's `md` breakpoint). */
  readonly isMobile = mediaQuerySignal(MOBILE_QUERY);

  /**
   * Desktop sidebar state.
   * - false → full width, labels visible
   * - true  → the icon-only rail, labels hidden
   * The two widths belong to AppShell (`railWidth`), not here. Ignored on mobile, which uses the
   * drawer.
   */
  readonly sidebarCollapsed = signal(false);

  /**
   * Compact mode: hides the horizontal topbar to save vertical space.
   * Desktop only — AppShell checks `!isMobile()` before using this.
   * Defaults to true (sidebar-first layout), so a cleared cache still looks the same —
   * hence testing against `'false'` rather than `'true'`.
   */
  readonly topbarHidden = signal(this.storage.get(COMPACT_MODE_KEY) !== 'false');

  /**
   * Toggles compact mode (shows/hides the topbar).
   * Only makes sense on desktop — the caller must check `!isMobile()` first.
   * Saves the new value to localStorage so it survives a refresh.
   */
  toggleTopbar(): void {
    const hidden = !this.topbarHidden();
    this.topbarHidden.set(hidden);
    this.storage.set(COMPACT_MODE_KEY, String(hidden));
  }
}
