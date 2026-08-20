import { NgOptimizedImage } from '@angular/common';
import { Component, computed, inject, linkedSignal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { AuthManager, ImpersonationManager } from '@core/auth';
import { injectT } from '@core/i18n';
import { NavigationStore, SessionStore, SubscriptionStore, TransferAlertsStore } from '@core/state';
import { CLOSE_BUTTON_PROPS, DrawerScrollBlocker, injectModalHistory } from '@core/ui';
import { WhatsappButton } from '@shared/ui';
import type { MenuItem } from 'primeng/api';
// The declarable, not `DrawerModule`: this is the eagerly-bundled shell, so anything the module
// re-exports would ship with it unused. Same reasoning as its child components.
import { Drawer } from 'primeng/drawer';
import { filter, map } from 'rxjs';
import { ImpersonationBadge } from './impersonation-badge/impersonation-badge';
import { LogoutButton } from './logout-button/logout-button';
import { getMenuItems, NavBadge, NavMenuItem } from './menu-items';
import { NavMenu } from './nav-menu/nav-menu';
import { NavToggle } from './nav-toggle/nav-toggle';
import { NotificationBell } from './notification-bell/notification-bell';
import { SubscriptionBanner } from './subscription-banner/subscription-banner';
import { UserAvatarMenu } from './user-avatar-menu/user-avatar-menu';

/**
 * The three widths the sidebar rail can take, as CSS lengths — see {@link AppShell.railWidth}.
 *
 * `collapsed` is deliberately not a Tailwind step: 58px is exactly twice the nav icon's distance
 * from the rail's left edge, which is what keeps the icons centred without shifting as the rail
 * animates. nav-menu.html's header comment carries the arithmetic; this is the half it has to match.
 *
 * `open` (224px, i.e. `w-56`) is one stop below the usual `w-64` — the labels are short, and 256px
 * of chrome ate too much of the tables this app is mostly made of.
 *
 * `mobile` is zero because the drawer overlays rather than displacing, which lets the topbar and
 * `<main>` read `--rail` unconditionally instead of branching on `isMobile()` a second and third time.
 */
const RAIL_WIDTH = {
  mobile: '0px',
  collapsed: '58px',
  open: '224px',
} as const;

/**
 * AppShellComponent — Root layout for all authenticated routes.
 *
 * Layout structure:
 * ┌─────────────────────────────────────────────────┐
 * │  Topbar (glass, hidden in compact mode)         │
 * ├──────────────┬──────────────────────────────────┤
 * │              │                                  │
 * │    Sidebar   │        <router-outlet>           │
 * │ (open/rail)  │                                  │
 * │              │                                  │
 * └──────────────┴──────────────────────────────────┘
 *
 * No pixel figures here on purpose — they used to be restated in this comment and drifted from the
 * template within one refactor. The rail width is `railWidth()` below; the breakpoint lives in
 * NavigationStore.
 *
 * Responsive behaviour:
 * - Desktop: Fixed sidebar, topbar starts at the sidebar edge
 * - Mobile:  Full-width topbar with hamburger, sidebar = PrimeNG Drawer overlay
 *
 * Compact mode (desktop only):
 * - Topbar is hidden; sidebar gains a logo header + user profile row in footer
 * - Toggle lives in the user profile dropdown menu (profile → "Hide navigation bar")
 */
@Component({
  selector: 'app-shell',
  imports: [
    RouterOutlet,
    RouterLink,
    NgOptimizedImage,
    Drawer,
    DrawerScrollBlocker,
    NavToggle,
    LogoutButton,
    SubscriptionBanner,
    ImpersonationBadge,
    NavMenu,
    NotificationBell,
    WhatsappButton,
    UserAvatarMenu,
  ],
  templateUrl: './app-shell.html',
  host: {
    // Publishes the rail geometry to the whole subtree — see `railWidth`.
    '[style.--rail]': 'railWidth()',
  },
})
export class AppShell {
  protected readonly closeButtonProps = CLOSE_BUTTON_PROPS;

  protected readonly impersonation = inject(ImpersonationManager);
  protected readonly t = injectT();
  /** Drives the Transfers menu badge (pending approvals awaiting this user). */
  protected readonly transferAlerts = inject(TransferAlertsStore);

  private readonly sessionStore = inject(SessionStore);
  private readonly subscriptionStore = inject(SubscriptionStore);
  private readonly auth = inject(AuthManager);
  private readonly router = inject(Router);
  private readonly navStore = inject(NavigationStore);

  // ── Layout signals ───────────────────────────────────────────────────────────

  /** Drives the mobile vs desktop layout branches. Breakpoint is NavigationStore's to define. */
  protected readonly isMobile = this.navStore.isMobile;

  /**
   * Desktop sidebar icon-only rail. Also drives the toggle chevron's rotation.
   *
   * The choice is store-owned: it has to survive the shell being destroyed on the way to a route
   * outside the shell's group (`/kiosk`, `/login`, the public short-code pages). What is read here
   * is that choice masked by the breakpoint, because below 768px there is no rail — only the
   * drawer — so a collapsed rail is not a state the layout can be in.
   *
   * The mask lives here rather than in the store because the store's signal is writable and a
   * `linkedSignal` throws the user's write away whenever anything it reads changes: masking there
   * made the 768px query a reset trigger, and a resize down to phone width and back discarded a rail
   * the user had expanded. A `computed` masks the answer without touching the stored choice.
   *
   * Every reader goes through this — the template, {@link railWidth}, {@link toggleMenuItem} — while
   * writes go to `navStore.sidebarCollapsed` directly, and only from the desktop branch.
   */
  protected readonly sidebarCollapsed = computed(
    () => !this.isMobile() && this.navStore.sidebarCollapsed(),
  );

  /**
   * The rail's current width, published as the `--rail` custom property on the host.
   *
   * One value, three consumers: the topbar's `left`, the rail's own `width`, and `<main>`'s
   * `margin-left` all read it. They used to be three separate ternaries in the template, each
   * restating the same two numbers, kept in step only by a comment asking the next reader to move
   * all three together — and with `w-56` beside `58px`, a grep for one number missed the others.
   *
   * The transitions still animate: `--rail` itself is not transitioned (an unregistered custom
   * property can't be), but changing it changes the computed value of `left`/`width`/`margin-left`,
   * and those carry the `transition-*` classes.
   *
   * Why each width is the number it is: {@link RAIL_WIDTH}.
   */
  protected readonly railWidth = computed(() => {
    if (this.isMobile()) return RAIL_WIDTH.mobile;
    return this.sidebarCollapsed() ? RAIL_WIDTH.collapsed : RAIL_WIDTH.open;
  });

  /**
   * Whether the topbar should be hidden.
   * Forced to false on mobile — compact mode is desktop-only.
   */
  protected readonly topbarHidden = computed(
    () => !this.isMobile() && this.navStore.topbarHidden(),
  );

  // ── User signals ─────────────────────────────────────────────────────────────

  protected readonly user = this.sessionStore.user;
  protected readonly userInitials = this.sessionStore.userInitials;

  // ── Derived presentation signals ─────────────────────────────────────────────

  /**
   * Navigation menu badges — maps a menu item's routerLink to the count to show on it.
   *
   * This is the only place that knows a badge exists: `getMenuItems` matches on routerLink and
   * never names a feature, so a second source is an entry here and nothing else. The aria label is
   * built here too, because only this side knows what the number counts.
   *
   * An absent entry, not a zero one, is how "no badge" is expressed.
   */
  private readonly menuBadges = computed<Record<string, NavBadge>>(() => {
    const badges: Record<string, NavBadge> = {};
    const pendingTransfers = this.transferAlerts.pendingCount();

    if (pendingTransfers) {
      badges['/transfers'] = {
        count: pendingTransfers,
        ariaLabel: this.t('nav.transfersPendingAria', { count: pendingTransfers }),
      };
    }

    return badges;
  });

  /**
   * Navigation menu tree — recomputed when session/subscription state or any
   * badge count changes.
   */
  protected readonly menuItems = computed(() =>
    getMenuItems(this.sessionStore, this.subscriptionStore, this.t, this.menuBadges()),
  );

  /**
   * URL of the most recent completed navigation.
   *
   * Seeded with the URL at construction time so a deep link or a browser refresh runs
   * through the same code path as an in-app navigation — that case used to need a
   * separate imperative call alongside the router subscription.
   */
  private readonly currentUrl = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );

  /**
   * Mobile drawer open/closed. Two-way bound to `<p-drawer [(visible)]>`, so it must stay writable —
   * `linkedSignal` is, unlike `computed`.
   *
   * Closes on a breakpoint change (never left open behind the desktop layout) and on any completed
   * navigation, including programmatic ones the tap handler never sees — a guard redirect, or
   * logging out from inside the drawer. {@link closeMobileDrawer} covers the case no navigation
   * reports: tapping the entry for the page you are already on.
   *
   * Must stay below `currentUrl` — a field initializer only sees fields already initialized.
   */
  protected readonly drawerVisible = injectModalHistory(
    linkedSignal<{ mobile: boolean; url: string }, boolean>({
      source: () => ({ mobile: this.isMobile(), url: this.currentUrl() }),
      computation: () => false,
    }),
  );

  /**
   * The one expanded parent nav item, by NavMenuItem.key — null when all are collapsed.
   *
   * Accordion: only ever one section is open, so this is a single key rather than a set of
   * them. A linkedSignal rather than a plain signal because it is both user-writable
   * (toggleMenuItem) and derived from the active route: landing on a child route has to
   * open its parent.
   *
   * `menuItems` is read *tracked*, so the derivation also re-runs when the menu itself changes.
   * That matters because `getMenuItems` returns an empty list while SubscriptionStore is still at
   * its restrictive `PaymentOnly` default — matching a deep link against nothing, and never getting
   * a second chance, would leave /admin/users with its parent section shut. This read used to be
   * `untracked` to keep locale changes from re-running route matching; that saved nothing, because
   * the keys and routerLinks are language-independent, so a rebuild for new labels recomputes the
   * identical key and linkedSignal drops the write as equal.
   */
  protected readonly expandedKey = linkedSignal<string, string | null>({
    source: this.currentUrl,
    computation: (url, previous) => {
      const activeParentKey = this.menuItems().find((item) =>
        item.children?.some((child) => child.routerLink && url.startsWith(child.routerLink)),
      )?.key;

      // A route under a parent opens that parent. A route that belongs to no parent (a
      // top-level item like /products) leaves whatever was open alone — navigating away
      // from a section shouldn't fold it up behind you.
      return activeParentKey ?? previous?.value ?? null;
    },
  });

  /**
   * PrimeNG MenuItem[] for the user profile dropdown (topbar + sidebar footer).
   * Reactively rebuilt whenever locale, mobile state, or topbarHidden changes.
   * — Desktop only: includes the Hide/Show navbar toggle item.
   */
  protected readonly userMenuItems = computed<MenuItem[]>(() => {
    const items: MenuItem[] = [
      {
        label: this.t('nav.profile'),
        icon: 'pi pi-user',
        command: () => void this.router.navigate(['/profile']),
      },
      { separator: true },
    ];

    // Navbar toggle only makes sense on desktop
    if (!this.isMobile()) {
      items.push(
        {
          label: this.navStore.topbarHidden() ? this.t('app.showNavbar') : this.t('app.hideNavbar'),
          icon: this.navStore.topbarHidden() ? 'pi pi-window-maximize' : 'pi pi-window-minimize',
          command: () => this.navStore.toggleTopbar(),
        },
        { separator: true },
      );
    }

    // The theme switch is no longer an item here — it renders as a segmented control in the menu's
    // `#start` slot (see UserAvatarMenu), so all three choices stay visible and picking one doesn't
    // close the popup. It still belongs to this menu because the choice is global and persisted.
    items.push({
      label: this.t('auth.logout'),
      icon: 'pi pi-sign-out',
      command: () => this.logout(),
    });

    return items;
  });

  /** Mobile: opens/closes the drawer. Desktop: collapses/expands the sidebar. */
  protected toggleSidebar(): void {
    if (this.isMobile()) this.drawerVisible.update((v) => !v);
    else this.navStore.sidebarCollapsed.update((v) => !v);
  }

  /** Expand or collapse a parent menu item. Leaf items have no key and never reach here. */
  protected toggleMenuItem(item: NavMenuItem): void {
    const key = item.key;
    if (!key) {
      return;
    }

    // The collapsed rail has no room for a child list and drops it, so a bare toggle here was a
    // dead click: the only entries with children are Management and Platform Management, which
    // means every /admin/* and /platform/* page was unreachable from the nav until the user
    // happened to re-open the rail from the header chevron. Opening a section opens the rail with
    // it. No mobile guard is needed: `sidebarCollapsed` above is already masked by the breakpoint, so
    // it reads false wherever there is no rail, and a tap inside the drawer falls through to the
    // plain accordion below.
    if (this.sidebarCollapsed()) {
      this.navStore.sidebarCollapsed.set(false);
      this.expandedKey.set(key);
      return;
    }

    // Accordion: opening a section closes whichever one was open, and tapping the open
    // section closes it.
    this.expandedKey.update((current) => (current === key ? null : key));
  }

  /**
   * Dismiss the mobile drawer after the user taps something inside it.
   *
   * Deliberately does *not* navigate: the drawer's links are real routerLinks and already
   * do that. (The previous version fired router.navigate() on top of the anchor's own
   * navigation, so every tap started two — the first getting cancelled by the second.)
   *
   * Kept alongside `drawerVisible`'s own URL-driven reset because tapping the entry for the page
   * you are already on has to close the drawer too, and that navigation is skipped, not
   * completed — so no router event arrives.
   */
  protected closeMobileDrawer(): void {
    this.drawerVisible.set(false);
  }

  /**
   * End the session. Page-scoped state (validation errors, the global dialog) is not cleared here:
   * `AuthManager.logout()` navigates to /login, and `provideNavigationReset()` clears it on every
   * NavigationStart — doing it again here would give one reset rule two owners.
   */
  protected logout(): void {
    this.auth.logout();
  }
}
