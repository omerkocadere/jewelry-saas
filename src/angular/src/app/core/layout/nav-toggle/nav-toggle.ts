import { booleanAttribute, Component, input, output } from '@angular/core';
import { injectT } from '@core/i18n';
import { Ripple } from 'primeng/ripple';

/**
 * The open/close control for the main navigation, shared by both shells: the mobile topbar (which
 * opens the drawer) and the desktop sidebar header (which collapses the rail).
 *
 * One component rather than the two copies this replaces. They were ~90% identical and had already
 * drifted — the two chevrons ended up at different sizes — which is the same failure the nav itself
 * hit before `NavMenu` merged its two versions.
 *
 * The shells differ in exactly two ways:
 * - `touch` — the mobile shell needs an invisible 44px hit area, because a 28px control is under the
 *   touch-target floor and this is the only way into the menu on a phone. Pointer shells don't.
 * - *placement*, which stays with the caller: the topbar centres it, the sidebar overhangs it on the
 *   rail's edge. That is a layout concern of the surrounding shell, not of the button.
 */
@Component({
  selector: 'app-nav-toggle',
  imports: [Ripple],
  templateUrl: './nav-toggle.html',
  // The host is the positioned box, so callers can place it with their own `absolute`/margin
  // classes and the button simply fills it.
  host: { class: 'inline-flex' },
})
export class NavToggle {
  /** Whether the navigation this controls is currently open — the drawer on mobile, the expanded
   *  rail on desktop. Drives `aria-expanded` and which way the chevron points. */
  readonly open = input.required<boolean, unknown>({ transform: booleanAttribute });

  /** Adds the invisible hit-area expander. On for touch shells only. */
  readonly touch = input(false, { transform: booleanAttribute });

  readonly toggled = output<void>();

  protected readonly t = injectT();
}
