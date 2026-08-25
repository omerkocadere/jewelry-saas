import { signal, Service } from '@angular/core';
import { injectLocalStorage } from '@core/utils/local-storage';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';

/**
 * The phone/desktop split, for screens that lay themselves out differently on the two — a filter
 * panel that becomes a drawer, an export button that loses its label.
 *
 * Not the navigation's breakpoint. That one is 1024px and belongs to AppShell; this stayed at 768
 * because it answers a different question, and the two were only ever the same number by accident.
 */
const MOBILE_QUERY = BREAKPOINT.belowMd;

/** Persists compact mode across refreshes. */
const COMPACT_MODE_KEY = 'ks-layout-compact';

/** Persists the desktop rail choice across refreshes and across the routes that unmount the shell. */
const RAIL_COLLAPSED_KEY = 'ks-layout-rail-collapsed';

/**
 * NavigationStore — the layout facts that outlive the shell, built with signals.
 *
 * Three things, and what they have in common is *lifetime*, not readership:
 *
 * - Are we on a phone (breakpoint: 768px)? Read by the filter panels, the export button, and the
 *   customer, vault and balance lists.
 * - Compact mode: is the topbar hidden? Also read by AI Studio, which sizes its canvas against it.
 * - Is the desktop sidebar collapsed to its icon rail?
 *
 * The last one is read by AppShell alone, and still belongs here: `/kiosk`, `/login` and the public
 * short-code routes sit outside the shell's route group, so the shell is destroyed on the way there
 * — and a rail the user deliberately collapsed must still be collapsed when they come back.
 *
 * Whether the *off-canvas panel* is open deliberately does not live here. That is transient view
 * state, and parked at root it outlived the shell that rendered it (logging out from inside the
 * open panel left it open over the next session's /home). It is AppShell's own signal, and dies
 * with it.
 */
@Service()
export class NavigationStore {
  private readonly storage = injectLocalStorage();

  /** True when the viewport is narrower than 768px (Tailwind's `md` breakpoint). */
  readonly isMobile = mediaQuerySignal(MOBILE_QUERY);

  /**
   * Compact mode: hides the horizontal topbar to save vertical space.
   *
   * This is the raw stored choice, which is what the "Show/Hide top bar" menu label has to read.
   * Whether the topbar is *actually* hidden is `AppShell.topbarHidden`, which masks this below
   * 1024px and owns the reason why. AI Studio reads this one too, to size its canvas.
   *
   * Defaults to true (sidebar-first layout), so a cleared cache still looks the same — hence
   * testing against `'false'` rather than `'true'`.
   */
  readonly topbarHidden = signal(this.storage.get(COMPACT_MODE_KEY) !== 'false');

  /**
   * The desktop sidebar's width choice: false → the 14rem panel, true → the 3rem icon rail.
   *
   * Says nothing about a phone, and is not derived from a breakpoint. Below 1024px the panel is
   * off-canvas — it is off-screen or over the page, never narrow — so "is the rail collapsed?" has
   * no answer down there and AppShell simply does not ask it.
   *
   * Persisted rather than defaulted per session: it is the same kind of fact as compact mode, a
   * deliberate choice about how much of the screen the chrome may take, and the user should have to
   * make it once. A `linkedSignal` on the breakpoint was tried and is worse — it threw the choice
   * away on any resize that crossed the stop, including a laptop being docked.
   */
  readonly railCollapsed = signal(this.storage.get(RAIL_COLLAPSED_KEY) === 'true');

  /** Toggles compact mode. Saved to localStorage so it survives a refresh. */
  toggleTopbar(): void {
    const hidden = !this.topbarHidden();
    this.topbarHidden.set(hidden);
    this.storage.set(COMPACT_MODE_KEY, String(hidden));
  }

  /** Collapses or expands the desktop rail. Saved to localStorage so it survives a refresh. */
  setRailCollapsed(collapsed: boolean): void {
    this.railCollapsed.set(collapsed);
    this.storage.set(RAIL_COLLAPSED_KEY, String(collapsed));
  }
}
