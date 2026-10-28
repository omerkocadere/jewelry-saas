import { NgOptimizedImage, NgTemplateOutlet } from '@angular/common';
import { Component, computed, effect, inject, linkedSignal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { AuthManager, ImpersonationManager } from '@core/auth';
import { injectT } from '@core/i18n';
import { OrderDuplicateAlerts } from '@core/services/order-duplicate-alerts';
import { NavigationStore, SessionStore, SubscriptionStore, TransferAlertsStore } from '@core/state';
import { injectModalHistory } from '@core/ui';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';
import { WhatsappButton } from '@shared/ui';
import type { MenuItem } from 'primeng/api';
import { ButtonDirective } from 'primeng/button';
import { blockBodyScroll, unblockBodyScroll } from 'primeng/dom';
// The declarables, not their module: this is the eagerly-bundled shell, so anything the module
// re-exports would ship with it unused.
import {
  Sidebar,
  SidebarAside,
  SidebarBackdrop,
  SidebarContent,
  SidebarFooter,
  SidebarHeader,
  SidebarLayout,
  SidebarMain,
  SidebarPanel,
  SidebarRail,
  SidebarSpacer,
  SidebarTrigger,
} from 'primeng/sidebar';
import { Tooltip } from 'primeng/tooltip';
import { filter, map } from 'rxjs';
import { ImpersonationBadge } from './impersonation-badge/impersonation-badge';
import { flatten, getMenuItems } from './menu-items';
import { NotificationBell } from './notification-bell/notification-bell';
import { OrderSound } from './order-sound/order-sound';
import { SidebarNav, type NavBadge } from './sidebar-nav/sidebar-nav';
import { SubscriptionBanner } from './subscription-banner/subscription-banner';
import { UserAvatarMenu } from './user-avatar-menu/user-avatar-menu';

/** The `id` the sidebar answers to — `pSidebarTrigger target` addresses it by this. */
const NAV_ID = 'app-nav';

/**
 * The widths the panel can have, and the `--rail` contract that follows from them.
 *
 * `panel` is 14rem rather than PrimeNG's 16rem default: in the layout every pixel it takes comes
 * off the tables this app is mostly made of, and the labels are short. `icon` is PrimeNG's own 3rem.
 *
 * `overlay` is deliberately *wider* than the panel it replaces, because off-canvas it competes with
 * nothing — it floats over the page, and the only thing it has to leave room for is a strip of
 * backdrop big enough to dismiss it with a thumb. 14rem there would be a needlessly cramped column
 * on the one screen that has room to spare. `min()` keeps that strip usable at every phone width
 * instead of picking one: 320px caps it on anything wide, and 85% keeps 56px of backdrop on a
 * 375px screen and 54px even on a 360px one.
 *
 * `railless` is not a width PrimeNG is ever told — it is what `--rail` reports while the panel
 * overlays rather than displaces the content.
 */
const NAV_WIDTH = {
  panel: '14rem',
  icon: '3rem',
  overlay: 'min(85vw, 20rem)',
  railless: '0px',
} as const;

/**
 * The topbar's height while it is on screen — the `--topbar` custom property's one source, and the
 * height the topbar itself is drawn at, so the two cannot drift.
 */
const TOPBAR_HEIGHT = '3.5rem';

/**
 * AppShell — the layout every authenticated route renders into.
 *
 * The chrome is PrimeNG's `Sidebar`, the compound navigation component: `p-sidebar-layout` wraps an
 * aside and a `p-sidebar-main`, and one input decides the responsive behaviour — `collapsible` is
 * `'offcanvas'` below 1024px (the panel slides over the page, behind a backdrop) and `'icon'` above
 * it (it shrinks to a 3rem rail instead of leaving). PrimeNG owns the widths, the transition, the
 * backdrop, the rail toggle, the `data-active` row highlight and the keyboard surface.
 *
 * This class owns what PrimeNG cannot know: which items exist for this user, which row the router
 * is on, where the panel's open state is *kept*, and the `--rail` custom property the four screens
 * with a pinned bottom bar read. The rows themselves belong to {@link SidebarNav}.
 *
 * ## The page scrolls; the panel does not scroll with it
 *
 * `p-sidebar-aside` is `position: absolute; height: 100%` of a `p-sidebar` that is a flex item of
 * the layout — so on a page taller than the viewport it is as tall as the *document*, and the menu
 * scrolls off the top with everything else. There are two ways out, and only one of them is
 * mobile-first:
 *
 * - Bound the layout to the viewport (`h-svh overflow-hidden`) and scroll inside `p-sidebar-main`.
 *   This moves the app's scroller off `<body>`, and `blockBodyScroll()` — the whole of PrimeNG's
 *   scroll lock, `.p-overflow-hidden { overflow: hidden; padding-right: … }` on `<body>` — then
 *   locks nothing and merely pads. Every modal Dialog and every `[blockScroll]` Drawer in the app
 *   loses its background lock. On a phone it also pins the browser's own toolbar open for good,
 *   because only a scrolling *document* collapses it: ~60px off a 667px screen, permanently.
 * - Pin the aside itself (`fixed h-dvh` on the element, in the template). The document keeps
 *   scrolling, so the toolbar keeps collapsing and every existing scroll lock keeps working, and
 *   the panel stays put. Horizontally nothing moves: `.p-sidebar` starts at the viewport's left
 *   edge, so PrimeNG's `left: 0` / `left: -14rem` mean the same thing either way.
 *
 * The second. It is also what shadcn's sidebar — the design PrimeNG ported this from — does.
 */
@Component({
  selector: 'app-shell',
  imports: [
    RouterOutlet,
    RouterLink,
    NgOptimizedImage,
    NgTemplateOutlet,
    ButtonDirective,
    Tooltip,
    Sidebar,
    SidebarAside,
    SidebarBackdrop,
    SidebarContent,
    SidebarFooter,
    SidebarHeader,
    SidebarLayout,
    SidebarMain,
    SidebarPanel,
    SidebarRail,
    SidebarSpacer,
    SidebarTrigger,
    SidebarNav,
    SubscriptionBanner,
    ImpersonationBadge,
    NotificationBell,
    OrderSound,
    WhatsappButton,
    UserAvatarMenu,
  ],
  templateUrl: './app-shell.html',
  host: {
    // Publishes the sidebar geometry to the whole subtree — see `railWidth` — and the topbar's, for
    // what sticks under it — see `topbarHeight`.
    '[style.--rail]': 'railWidth()',
    '[style.--topbar]': 'topbarHeight()',
  },
})
export class AppShell {
  protected readonly navId = NAV_ID;
  /** For the template's `[iconWidth]`. Read out of the same object as `railWidth`, so what PrimeNG
   * draws and what `--rail` reports cannot drift apart. */
  protected readonly iconWidth = NAV_WIDTH.icon;

  protected readonly impersonation = inject(ImpersonationManager);
  protected readonly t = injectT();
  /** Drives the Transfers menu badge (pending approvals awaiting this user). */
  protected readonly transferAlerts = inject(TransferAlertsStore);
  /** Drives the Siparişler menu badge (orders that may duplicate another). */
  private readonly duplicateAlerts = inject(OrderDuplicateAlerts);

  private readonly sessionStore = inject(SessionStore);
  private readonly subscriptionStore = inject(SubscriptionStore);
  private readonly auth = inject(AuthManager);
  private readonly router = inject(Router);
  private readonly navStore = inject(NavigationStore);

  // ── Routing ──────────────────────────────────────────────────────────────────

  /**
   * URL of the most recent completed navigation.
   *
   * Seeded with the URL at construction time so a deep link or a browser refresh runs through the
   * same code path as an in-app navigation.
   */
  private readonly currentUrl = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );

  /**
   * The current URL with the query and fragment cut off — the part a menu link can match, and the
   * granularity at which "the user is on a different screen now" is true.
   *
   * Declared here rather than beside the menu that also reads it: {@link drawerOpen} sources it,
   * and a class field cannot read one declared below it.
   */
  private readonly activePath = computed(() => this.currentUrl().split(/[?#]/)[0]);

  // ── Layout ───────────────────────────────────────────────────────────────────

  /**
   * Whether the sidebar has to leave the layout and become an overlay.
   *
   * 1024px, which is the Sidebar component's own documented boundary — "below 1024px the sidebar
   * turns into an offcanvas overlay with a backdrop; above that it stays in icon mode".
   * Deliberately *not* `NavigationStore.isMobile`: that is the app's 768px phone/desktop split,
   * read by the filter panels and export buttons, and it is the wrong question here. Between 768
   * and 1024 a 14rem panel plus content does not fit, which is exactly the band this covers and
   * that one doesn't.
   */
  protected readonly isOffcanvas = mediaQuerySignal(BREAKPOINT.belowLg);

  /**
   * Whether the off-canvas panel is showing. Phone-only, transient, and dies with the shell —
   * parked in a store it outlived the session that opened it.
   *
   * A `linkedSignal`, because this fact has a *lifetime*, and the two things that end it are both
   * states rather than events. Sourcing it on them makes those endings structural, instead of an
   * obligation on every call site that might one day cause one:
   *
   * - **The breakpoint.** Without it the flag outlives the trip out of off-canvas and back, so a
   *   tablet rotated to landscape and home again, or a laptop undocked and redocked, reopens a
   *   panel nobody touched. {@link pageLocked} follows it, so the page behind is scroll-locked
   *   under a backdrop the user never asked for, and their next Back press is spent dismissing it.
   * - **The path.** A tap on a row is not the only way to leave a page. A guard redirect or an
   *   interceptor bouncing an unauthorised user navigates with no click anywhere, and PrimeNG's
   *   outside-click, backdrop and Escape handlers all need a gesture — nothing would close it.
   *
   * Safe here in the way it was not for {@link navOpen}: a linked signal discards writes when its
   * source recomputes, and opening the drawer moves neither the breakpoint nor the path. The only
   * write it can throw away is a stale one, which is the whole point of using it.
   *
   * The path, not the full URL — a filter or a page number written to the query string is the same
   * screen, and folding the menu away on it would be a reset with no navigation behind it.
   */
  private readonly drawerOpen = linkedSignal<{ offcanvas: boolean; path: string }, boolean>({
    source: () => ({ offcanvas: this.isOffcanvas(), path: this.activePath() }),
    computation: () => false,
  });

  /**
   * Whether the panel is open, in whichever sense the current breakpoint gives that word.
   *
   * Two different facts wear one name here, and keeping them as two signals is the whole point: on
   * a phone it is *this drawer, right now*, on a desk it is *the width the user chose*, which has
   * to survive a navigation, a refresh, and a trip through /kiosk.
   *
   * Derived, never a `linkedSignal` over the two *together* — though each half is welcome to be
   * one, and {@link drawerOpen} is. A linked signal throws the user's write away every time its
   * source recomputes, so any signal that ends up in that source silently becomes a reset, and
   * these two want opposite sources. The rail has to survive both: with the URL in there the
   * desktop panel sprang back open on every completed navigation, and with the breakpoint in there
   * a window dragged narrow and back re-expanded a rail the user had collapsed. The drawer has to
   * survive neither. One signal cannot hold both answers — that is the shape being wrong, not the
   * wiring, and it is why there are two, each with the lifetime its own fact has.
   */
  protected readonly navOpen = computed(() =>
    this.isOffcanvas() ? this.drawerOpen() : !this.navStore.railCollapsed(),
  );

  /**
   * Every write PrimeNG makes to `open` lands here: the rail, the trigger, the backdrop, Escape,
   * and its own outside-click handler. Each goes to whichever signal owns the answer at this width,
   * so `navOpen()` always agrees with what PrimeNG just set and the binding never fights it.
   */
  protected setNavOpen(open: boolean): void {
    if (this.isOffcanvas()) this.drawerOpen.set(open);
    else this.navStore.setRailCollapsed(!open);
  }

  /**
   * True only while the panel is actually the 3rem rail.
   *
   * Masks `NavigationStore.railCollapsed` the way {@link topbarHidden} masks its stored choice: the
   * store holds what the user picked, this holds what is on screen. Below 1024px the panel is
   * off-screen or over the page, never narrow, so the stored answer does not apply there and
   * {@link SidebarNav} must not dress its rows for a rail.
   */
  protected readonly railCollapsed = computed(() => !this.isOffcanvas() && !this.navOpen());

  /**
   * The sidebar's current width, published as the `--rail` custom property on the host.
   *
   * PrimeNG's spacer lays `<p-sidebar-main>` out for us, so nothing here offsets the content. This
   * exists for the one thing flex layout cannot reach: the `position: fixed` action bars on the
   * POS, count, transfer and sales screens, which are viewport-relative and so have to be told
   * where the sidebar ends. Zero while off-canvas, because there it overlays rather than displaces.
   */
  protected readonly railWidth = computed(() => {
    if (this.isOffcanvas()) return NAV_WIDTH.railless;
    return this.navOpen() ? NAV_WIDTH.panel : NAV_WIDTH.icon;
  });

  /** What PrimeNG is told the expanded panel measures — see {@link NAV_WIDTH}. */
  protected readonly panelWidth = computed(() =>
    this.isOffcanvas() ? NAV_WIDTH.overlay : NAV_WIDTH.panel,
  );

  /**
   * Whether the topbar is hidden (compact mode, the user's own persisted choice).
   *
   * Masked by {@link isOffcanvas}: below 1024px the panel is off-canvas, so the topbar carries the
   * only `pSidebarTrigger` there is and hiding it would strand the navigation. Above that the
   * sidebar's own header holds the toggle, so the topbar is free to go.
   */
  protected readonly topbarHidden = computed(
    () => !this.isOffcanvas() && this.navStore.topbarHidden(),
  );

  /**
   * How much of the viewport's top the topbar covers, published as `--topbar`: zero in compact mode.
   *
   * The topbar is sticky, so anything a page pins with `position: sticky` slides under it unless it
   * sticks that far down — the POS fiş beside the trays is the one that does.
   */
  protected readonly topbarHeight = computed(() => (this.topbarHidden() ? '0px' : TOPBAR_HEIGHT));

  /** True while the page behind the open off-canvas panel must not move. */
  protected readonly pageLocked = computed(() => this.isOffcanvas() && this.navOpen());

  constructor() {
    // Back closes the panel instead of leaving the page — the same stack every dialog and drawer in
    // the app is on, and the shell's own panel is the overlay a phone user opens most.
    //
    // Only the off-canvas panel is a dismissable overlay: on a desk the panel is part of the
    // layout, and arming Back for it would park a history entry there for the whole session.
    injectModalHistory(this.pageLocked, () => {
      this.drawerOpen.set(false);
      return true;
    });

    // Lock the page behind the open panel. Without it a swipe that misses the panel scrolls the
    // screen underneath, and dismissing the menu leaves the user somewhere else on the page.
    //
    // PrimeNG's own primitive, not a hand-rolled one, so this lock and every Dialog's and Drawer's
    // are the same lock. The marker rides on the aside in the template for the same reason
    // `DrawerScrollBlocker` sets it: Dialog counts those markers before releasing `<body>`, and a
    // dialog opened over the menu and then closed would otherwise take this lock with it.
    effect((onCleanup) => {
      if (!this.pageLocked()) return;
      blockBodyScroll();
      onCleanup(() => unblockBodyScroll());
    });
  }

  // ── User ─────────────────────────────────────────────────────────────────────

  protected readonly user = this.sessionStore.user;
  protected readonly userInitials = this.sessionStore.userInitials;

  // ── Navigation ───────────────────────────────────────────────────────────────

  /**
   * Navigation menu badges — maps a menu row's `routerLink` to the count to show on it.
   *
   * This is the only place that knows a badge exists: `getMenuItems` names no feature's counter and
   * `SidebarNav` matches on routerLink, so a second source is an entry here and nothing else. The
   * aria label is built here too, because only this side knows what the number counts.
   *
   * An absent entry, not a zero one, is how "no badge" is expressed.
   */
  protected readonly menuBadges = computed<Record<string, NavBadge>>(() => {
    const badges: Record<string, NavBadge> = {};
    const pendingTransfers = this.transferAlerts.pendingCount();
    const pendingVaultTransfers = this.transferAlerts.vaultPendingCount();

    if (pendingTransfers) {
      badges['/transfers'] = {
        count: pendingTransfers,
        ariaLabel: this.t('nav.transfersPendingAria', { count: pendingTransfers }),
      };
    }

    if (pendingVaultTransfers) {
      badges['/my-vault/transfers'] = {
        count: pendingVaultTransfers,
        ariaLabel: this.t('nav.vaultTransfersPendingAria', { count: pendingVaultTransfers }),
      };
    }

    const duplicates = this.duplicateAlerts.count();
    if (duplicates) {
      badges['/order-tracking'] = {
        count: duplicates,
        ariaLabel: this.t('nav.orderDuplicatesAria', { count: duplicates }),
      };
    }

    return badges;
  });

  /** The navigation tree, in sections. Rebuilt when who-you-are or the locale changes. */
  protected readonly menuSections = computed(() =>
    getMenuItems(this.sessionStore, this.subscriptionStore, this.t),
  );

  /**
   * The one menu link the current page belongs to, or `undefined` off-menu.
   *
   * **Longest match wins, and that is the whole design.** The obvious alternative — a
   * `routerLinkActive` per row — cannot express this: it matches by prefix, so `/my-vault/manage`
   * lit "Kasa" *and* "Kasa Yönetimi", and the usual fix (mark the shorter link `exact`) buys the
   * first row's silence by making `/customers/123` light nothing at all. Which row is active is a
   * fact about the *set* of links, so it is decided once, here, over the whole set — and
   * `/products/42` still lights "Ürünler", the row the user actually navigated through.
   *
   * It also costs one memoized computed instead of ~23 router subscriptions and content queries,
   * one per link, for the app's lifetime. PrimeNG's own examples drive `[isActive]` from component
   * state exactly like this; it ships no router integration of its own.
   */
  protected readonly activeLink = computed(() => {
    const path = this.activePath();
    let best: string | undefined;

    for (const { routerLink } of flatten(this.menuSections().flat())) {
      // `startsWith(link + '/')`, not `startsWith(link)`: '/sales-summary' is not under '/sales'.
      if (!routerLink || !(path === routerLink || path.startsWith(routerLink + '/'))) continue;
      if (!best || routerLink.length > best.length) best = routerLink;
    }

    return best;
  });

  /**
   * PrimeNG MenuItem[] for the user profile dropdown (topbar + sidebar footer).
   * Rebuilt whenever locale, breakpoint or compact mode changes.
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

    // Hiding the topbar only makes sense where the sidebar stays in the layout to fall back on.
    if (!this.isOffcanvas()) {
      items.push(
        {
          label: this.navStore.topbarHidden() ? this.t('app.showNavbar') : this.t('app.hideNavbar'),
          icon: this.navStore.topbarHidden() ? 'pi pi-window-maximize' : 'pi pi-window-minimize',
          command: () => this.navStore.toggleTopbar(),
        },
        { separator: true },
      );
    }

    // The theme switch is not an item here — it renders as a segmented control in the menu's
    // `#start` slot (see UserAvatarMenu), so all three choices stay visible and picking one doesn't
    // close the popup. It still belongs to this menu because the choice is global and persisted.
    items.push({
      label: this.t('auth.logout'),
      icon: 'pi pi-sign-out',
      command: () => this.logout(),
    });

    return items;
  });

  /**
   * Close the off-canvas panel after a tap on any link inside it — a menu row, or the wordmark.
   *
   * Bound on the whole panel rather than on the menu, so the header's brand link is covered by the
   * same rule as the rows; it used to leave the menu hanging open over /home. Only while
   * off-canvas: in the layout the panel stays put, and folding it away on every click there is the
   * opposite of what was asked for.
   *
   * This is one half of the close-on-navigate rule, and the smaller half. {@link drawerOpen} ends
   * on every completed navigation, including the programmatic ones no click reports. What no router
   * can report is a tap on the row for the page already on screen: it navigates nowhere, so the
   * path never changes and nothing resets. The wordmark over /home was exactly that, and covering
   * it is this handler's whole job.
   *
   * Only `(click)`: Enter on an anchor dispatches a click of its own, so the keyboard path arrives
   * here too.
   */
  protected dismissOnLink(event: Event): void {
    if (!this.isOffcanvas()) return;
    if ((event.target as Element | null)?.closest('a[href]')) this.drawerOpen.set(false);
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
