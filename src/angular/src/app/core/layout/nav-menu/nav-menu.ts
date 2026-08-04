import { booleanAttribute, Component, computed, input, output } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { injectT } from '@core/i18n';
import { Badge } from 'primeng/badge';
import { Ripple } from 'primeng/ripple';
import { Tooltip } from 'primeng/tooltip';
import { NAV_ROW_ACTIVE, NAV_ROW_IDLE, NavMenuItem } from '../menu-items';

/** Which shell the nav is rendering into: the desktop sidebar rail, or the mobile drawer panel. */
export type NavVariant = 'rail' | 'drawer';

/**
 * The app's main navigation, rendered by both shells: the persistent desktop sidebar and the mobile
 * drawer.
 *
 * One component rather than the two near-identical ones this replaces — that split was ~85% copy,
 * and it had already cost us: the two `@for` blocks drifted until the drawer's track expression
 * resolved to `undefined` for every "coming soon" placeholder at once.
 *
 * The shells differ in exactly two ways, both inputs:
 * - `variant` — which shell this is. It decides four things at once (scroll container, row padding,
 *   type scale, child weight), which is why it names the shell rather than any one of them: as
 *   `dense` it read as a type-scale knob while also deciding whether the nav was a flex-growing
 *   scroll container, and a third mount could not have asked for one without the others.
 * - `collapsed` — the desktop icon-only rail. It hides the labels, which is *why* it also turns on
 *   the icon tooltips and the badge-as-a-dot fallback; the drawer never collapses, so it needs no
 *   tooltip knob of its own.
 */
@Component({
  selector: 'app-nav-menu',
  imports: [RouterLink, RouterLinkActive, Ripple, Tooltip, Badge],
  templateUrl: './nav-menu.html',
  // 'display: contents' makes the host element invisible to the layout engine, so the inner <nav>
  // participates directly in the parent flex/grid container instead of being wrapped by an extra
  // DOM node.
  host: { class: 'contents' },
})
export class NavMenu {
  readonly menuItems = input.required<NavMenuItem[]>();
  /** Key of the single expanded parent item, or null when the accordion is fully closed. */
  readonly expandedKey = input<string | null>(null);
  readonly collapsed = input(false, { transform: booleanAttribute });

  /** Which shell is rendering this nav. See the class comment for why it is one name, not four. */
  readonly variant = input<NavVariant>('rail');

  readonly itemToggled = output<NavMenuItem>();
  /** Fires when the user activates any nav link, so the drawer shell can dismiss itself. */
  readonly navigated = output<void>();

  protected readonly t = injectT();
  /** The row's colours, picked by state rather than layered — see the constants for why. */
  protected rowState(active: boolean): string {
    return active ? NAV_ROW_ACTIVE : NAV_ROW_IDLE;
  }

  protected readonly isDrawer = computed(() => this.variant() === 'drawer');

  /**
   * The rail owns its scrolling — it is a flex child that has to grow into the space between the
   * logo header and the footer, and scroll once the menu outgrows it. The drawer does not: PrimeNG's
   * panel already scrolls and already brings its own padding, so a second scroll container inside it
   * would trap the wheel.
   */
  protected readonly navLayout = computed(() =>
    this.isDrawer() ? 'py-2' : 'flex-1 p-2 overflow-y-auto',
  );

  /**
   * Row padding, and the one place the two shells' ergonomics differ. The drawer is driven by
   * thumbs, so its rows keep the 12px pad that makes them comfortably tappable; the desktop rail is
   * driven by a pointer, where 8px of *vertical* pad is comfortable and buys roughly two more items
   * of visible menu before the rail has to scroll.
   *
   * The horizontal 12px is not a taste call — it is part of what centres the icon in the collapsed
   * rail, so the icon can hold its position instead of sliding as the rail animates. The full
   * arithmetic, and the rail width that has to match it, are in the template's header comment.
   */
  protected readonly rowPadding = computed(() => (this.isDrawer() ? 'p-3' : 'px-3 py-2'));

  /** Same split for expanded children. They only render while the rail is open, so their horizontal
   *  pad is free of the centring constraint and simply matches the parent. */
  protected readonly childRowPadding = computed(() => (this.isDrawer() ? 'p-2.5' : 'px-3 py-2'));

  /** The rail is an accordion — at most one parent is open, so this is a plain key match. */
  protected isExpanded(item: NavMenuItem): boolean {
    return item.key === this.expandedKey();
  }

  /**
   * Whether this parent's child list is actually on screen.
   *
   * Distinct from {@link isExpanded} because the collapsed rail has no room for the children and
   * drops them. `aria-expanded` has to follow *this*, not the accordion key: announcing a section as
   * expanded while its panel is not rendered sends a screen-reader user looking for content that
   * isn't there. (The shell opens the rail before opening a section, so the two only disagree for
   * the frame in between — but the attribute must not be the thing that decides that.)
   */
  protected isPanelOpen(item: NavMenuItem): boolean {
    return this.isExpanded(item) && !this.collapsed();
  }

  /**
   * Stable identity for `@for (…; track …)`.
   *
   * The fall-through is load-bearing: only expandable parents carry a `key`, and the "coming soon"
   * placeholders are inert so they carry no `routerLink` either. Tracking on `key ?? routerLink`
   * alone therefore resolves to `undefined` for *every* placeholder at once, and Angular rejects
   * duplicate track keys (NG0955). Labels are unique within a menu, so they close the gap.
   */
  protected itemId(item: NavMenuItem): string {
    return item.key ?? item.routerLink ?? item.label;
  }
}
