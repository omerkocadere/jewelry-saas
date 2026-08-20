import { linkedSignal, signal, Service } from '@angular/core';
import { injectLocalStorage } from '@core/utils/local-storage';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';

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
const MOBILE_QUERY = BREAKPOINT.belowMd;

/**
 * Below this the rail starts collapsed.
 *
 * The 768-1023px band is the worst layout in the app without this: the desktop rail snaps on at
 * 768px and takes 224px — 29% of the screen — so a 768px tablet is left 496px of content, less than
 * the 592px a 640px phone gets. Two call sites already work around it by hand (`ai-studio.html` and
 * `transfer-list.html` both reach for `lg` and say why). Collapsed, the rail costs 58px and the same
 * tablet keeps 662px.
 *
 * A `linkedSignal` rather than a plain default: it follows the breakpoint when the window crosses
 * it, and still lets the user expand the rail on a tablet — that choice just does not outlive the
 * next crossing.
 */
const RAIL_COLLAPSED_QUERY = BREAKPOINT.belowLg;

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
 * must still be collapsed when they come back.
 *
 * It is not saved the way `topbarHidden` is, and deliberately so: it is a `linkedSignal` on the
 * breakpoint, so the choice outlives every navigation and only a window that crosses 1024px resets
 * it — see {@link RAIL_COLLAPSED_QUERY} for why that crossing is allowed to win.
 */
@Service()
export class NavigationStore {
  private readonly storage = injectLocalStorage();

  /** True when the viewport is narrower than 768px (Tailwind's `md` breakpoint). */
  readonly isMobile = mediaQuerySignal(MOBILE_QUERY);

  /** True below 1024px, where the full-width rail costs more than it gives. */
  private readonly railStartsCollapsed = mediaQuerySignal(RAIL_COLLAPSED_QUERY);

  /**
   * The user's rail choice, and only that.
   * - false → full width, labels visible
   * - true  → the icon-only rail, labels hidden
   * The two widths belong to AppShell (`railWidth`), not here.
   *
   * Deliberately says nothing about mobile. Below 768px there is no rail to collapse, only the
   * drawer, so the question has no answer there — but that masking belongs to the reader, not to
   * this signal, and `AppShell.sidebarCollapsed` is where it happens. Folding `isMobile()` into the
   * computation here was tried and is wrong: a `linkedSignal` discards the user's write whenever any
   * signal it *reads* changes, so tracking the 768px query made a trip down to a phone width and
   * back throw away a rail the user had deliberately expanded — measured, 224px → 58px on a
   * 900 → 700 → 900 resize that never touches 1024px. The only crossing allowed to win is the one
   * {@link RAIL_COLLAPSED_QUERY} describes.
   */
  readonly sidebarCollapsed = linkedSignal(() => this.railStartsCollapsed());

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
