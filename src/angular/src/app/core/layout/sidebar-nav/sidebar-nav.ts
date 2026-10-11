import { booleanAttribute, Component, computed, input, linkedSignal, output } from '@angular/core';
import { injectT } from '@core/i18n';
import { RouterLink } from '@angular/router';
import {
  SidebarGroup,
  SidebarGroupContent,
  SidebarMenu,
  SidebarMenuBadge,
  SidebarMenuButton,
  SidebarMenuItem,
  SidebarMenuSub,
  SidebarMenuSubButton,
  SidebarMenuSubItem,
} from 'primeng/sidebar';
import { Divider } from 'primeng/divider';
import { Tooltip } from 'primeng/tooltip';
import type { NavItem, NavSection, NavUnavailable } from '../menu-items';

/** A notification count to hang off a menu row, addressed by that row's `routerLink`. */
export interface NavBadge {
  count: number;
  /**
   * Screen-reader text for the count. The badge renders a bare number, which says nothing about
   * what it counts. Supplied by the caller rather than derived here, so the wording stays specific
   * to whatever source populated it.
   */
  ariaLabel: string;
}

/** Trailing glyph for an inert row — the one part of "unavailable" that survives with no text. */
const UNAVAILABLE_ICON: Record<NavUnavailable, string> = {
  module: 'pi pi-lock',
};

/**
 * No margin of its own. PrimeNG's divider brings `1rem` above and below, and each group already pads
 * itself — together they opened a gap wider than a row, which reads as the end of the menu rather
 * than a break inside it.
 */
const DIVIDER_TOKENS = { horizontal: { margin: '0' } };

/**
 * SidebarNav — the rows of the navigation panel.
 *
 * Split from {@link AppShell} because it answers a different question. The shell owns *where the
 * panel is* (off-canvas below 1024px, an icon rail above it, how wide, whether the topbar is on);
 * this owns *what a row looks like in each of those states* — which is where every accessibility
 * and affordance decision lives, and where they can be read in one screen.
 *
 * ## The 3rem rail is the constraint that shapes this file
 *
 * PrimeNG's own stylesheet blanks three things while `data-collapsible="icon"` is on the sidebar
 * (`@primeuix/styles/dist/sidebar`), and each one costs a row something it needs:
 *
 * | Hidden on the rail       | What it costs                | Answered here by            |
 * | ------------------------ | ---------------------------- | --------------------------- |
 * | `.p-sidebar-menu-sub`    | a group's children, entirely | {@link expandRequested}     |
 * | `.p-sidebar-menu-badge`  | the pending count            | a dot on the icon           |
 * | the label (clipped)      | the row's visible name       | `pTooltip`, every row       |
 *
 * The first is the sharp one: a `collapsible` row on the rail toggles `data-open`, rotates its
 * chevron and reveals nothing, so /admin/* and /platform/* were simply unreachable until the user
 * happened to widen the panel again. A group on the rail is therefore *not* rendered as a
 * disclosure at all — it is a plain row that widens the panel and opens itself, which is what
 * clicking a section on a collapsed rail means everywhere else.
 */
@Component({
  selector: 'app-sidebar-nav',
  imports: [
    RouterLink,
    Divider,
    Tooltip,
    SidebarGroup,
    SidebarGroupContent,
    SidebarMenu,
    SidebarMenuBadge,
    SidebarMenuButton,
    SidebarMenuItem,
    SidebarMenuSub,
    SidebarMenuSubButton,
    SidebarMenuSubItem,
  ],
  templateUrl: './sidebar-nav.html',
  host: {
    // No box of its own: `p-sidebar-content` is a flex column and `p-sidebar-group` is what belongs
    // in it. `contents` is safe here precisely because this host carries no role — the navigation
    // landmark is on `p-sidebar-content`, where the panel's header and footer are already outside it.
    style: 'display: contents',
  },
})
export class SidebarNav {
  /** One `p-sidebar-group` each, a divider between them — see {@link NavSection}. */
  readonly sections = input.required<readonly NavSection[]>();

  /**
   * The one row the current page belongs to, decided over the whole link set — see
   * `AppShell.activeLink` for why that cannot be a per-row `routerLinkActive`.
   */
  readonly activeLink = input<string>();

  /** `routerLink` → count. A row whose link has no entry renders no badge; absent, never zero. */
  readonly badges = input<Record<string, NavBadge | undefined>>({});

  /**
   * True only on the 3rem icon rail — never while the panel is off-canvas, where it is off-screen
   * rather than narrow and every row is about to be rendered at full width.
   */
  readonly collapsed = input(false, { transform: booleanAttribute });

  /** Asks the shell to widen the panel. The only way to reach a group's children from the rail. */
  readonly expandRequested = output<void>();

  protected readonly t = injectT();
  protected readonly unavailableIcon = UNAVAILABLE_ICON;
  protected readonly dividerTokens = DIVIDER_TOKENS;

  /** The group holding the active row, if the active row is in one. */
  private readonly activeGroupId = computed(
    () =>
      this.sections()
        .flat()
        .find((item) => item.children?.some((c) => c.routerLink === this.activeLink()))?.id,
  );

  /**
   * Which groups are open.
   *
   * Seeded from the active group so a deep link into /admin/users arrives with Management already
   * open, and *merged* rather than replaced on every recompute: a section the user opened by hand
   * stays open when they navigate, and nothing folds up behind them. A plain `linkedSignal` would
   * discard those writes each time the route moved into a different group.
   */
  private readonly openGroups = linkedSignal<string | undefined, ReadonlySet<string>>({
    source: () => this.activeGroupId(),
    computation: (activeId, previous) =>
      new Set([...(previous?.value ?? []), ...(activeId ? [activeId] : [])]),
  });

  protected isOpen(item: NavItem): boolean {
    return this.openGroups().has(item.id);
  }

  /** PrimeNG proposes the new state (its own click handler toggles); this records it. */
  protected setOpen(item: NavItem, open: boolean): void {
    this.openGroups.update((ids) => {
      const next = new Set(ids);
      if (open) next.add(item.id);
      else next.delete(item.id);
      return next;
    });
  }

  /**
   * A group tapped on the icon rail: widen the panel and open that group.
   *
   * Never a toggle. On the rail the children are `display: none`, so the row carries no state the
   * user can see — treating the tap as "close" would answer a request to *look inside* by hiding
   * the panel's contents.
   */
  protected openFromRail(item: NavItem): void {
    this.setOpen(item, true);
    this.expandRequested.emit();
  }

  /** Why an inert row cannot be opened — the tooltip, and the tail of its accessible name. */
  protected reason(): string {
    return this.t('nav.moduleLocked');
  }

  protected badgeOf(item: NavItem): NavBadge | undefined {
    return item.routerLink ? this.badges()[item.routerLink] : undefined;
  }

  /**
   * What a group's children are waiting with, in a screen reader's words, for the group's own row to
   * say — or null while none of them has a count.
   *
   * <p>A child's count is only seen with its group open at full width: a closed group and the icon
   * rail both hide it, and a pending request nobody can see is one nobody answers. The group's row
   * therefore carries a dot (and these words for a screen reader) whenever any child has a count.</p>
   *
   * <p>Null, not an empty string, for "none": whether the dot is drawn must not hang on what a
   * badge's label happens to say.</p>
   */
  protected childBadgeLabel(item: NavItem): string | null {
    const labels = (item.children ?? []).flatMap((child) => this.badgeOf(child)?.ariaLabel ?? []);
    return labels.length ? labels.join(', ') : null;
  }
}
