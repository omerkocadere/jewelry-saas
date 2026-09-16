import type { TranslateFn } from '@core/i18n';
import { SessionStore, SubscriptionStore } from '@core/state';

/**
 * Why a row is in the menu but cannot be opened.
 *
 * Two reasons, and the user has to be able to tell them apart: `module` is a feature this tenant
 * could buy, `notBuilt` is one nobody has yet. Carried as the reason rather than as a pre-rendered
 * badge or tooltip string, so the *presentation* of "unavailable" — dimming, the lock glyph, the
 * explanation, where each of those survives on a 3rem rail — is decided once in `SidebarNav` and
 * not spread across this factory.
 */
export type NavUnavailable = 'module' | 'notBuilt';

/**
 * A navigation entry — one row of the sidebar, and the source of the home screen's quick-access
 * tiles.
 *
 * Deliberately **not** an extension of PrimeNG's `MenuItem`. Nothing here is ever handed to a
 * PrimeNG component as a model: the Sidebar is a compound API built from explicit markup, so
 * inheriting `MenuItem` bought no binding and imported twenty fields this app has no answer for
 * (`command`, `target`, `expanded`, `queryParams`, …) plus a `routerLink` typed `any`, which is
 * exactly the field every consumer needs narrowed.
 */
export interface NavItem {
  /**
   * Stable identity, unique across the whole tree.
   *
   * Not derived from the label: `nav.aiStudio` is emitted twice for a user holding both SuperAdmin
   * and TenantAdmin — once as a tenant leaf, once as the platform group — and tracking a `@for` on
   * the label makes that pair collide (NG0955, rows dropped or mis-associated). Not derived from
   * `routerLink` either, since a group and an unbuilt feature have none.
   */
  readonly id: string;
  readonly label: string;
  readonly icon: string;
  /** Absent on a group header and on a feature that is not built yet — both are inert rows. */
  readonly routerLink?: string;
  /** Sub-label for the home screen's tiles. Never rendered in the sidebar. */
  readonly description?: string;
  /** Set when the row must render inert; absent means the row is a working link. */
  readonly unavailable?: NavUnavailable;
  readonly children?: readonly NavItem[];
}

/** A feature that exists in the product but is not in this tenant's plan. */
const LOCKED = { unavailable: 'module' } as const satisfies Pick<NavItem, 'unavailable'>;

/** A feature that is not built yet. Same inert row; the reason — and so the wording — differs. */
const NOT_BUILT = { unavailable: 'notBuilt' } as const satisfies Pick<NavItem, 'unavailable'>;

/**
 * Menu factory — the whole navigation tree.
 *
 * @param session      who is looking (role and plan modules decide what exists)
 * @param subscription plan state; PaymentOnly users get no menu at all
 * @param t            translation function from `injectT()`
 *
 * Notification counts are deliberately absent: they are hung on rows by `SidebarNav`, keyed on
 * `routerLink`, so this factory names no individual feature's counter and the home screen never
 * sees one. Add a new source in `AppShell.menuBadges`, never here.
 *
 * PaymentOnly users get an empty menu: the interceptor should already have them at
 * /subscription/payment, and this is the defensive half of that.
 */
export function getMenuItems(
  session: SessionStore,
  subscription: SubscriptionStore,
  t: TranslateFn,
): NavItem[] {
  if (subscription.isPaymentOnly()) return [];

  const items: NavItem[] = [
    {
      id: 'home',
      label: t('nav.home'),
      icon: 'pi pi-home',
      routerLink: '/home',
    },
    // Stock and what the shop prices it from, under one heading — the same grouping that pulled the
    // three customer rows together. Ürünler itself keeps no gating: every role opens the catalogue.
    // Sarrafiye is admin-only, matching its endpoint's TenantAdmin policy and its route's guard, or
    // the group would show a seller a link that bounces them to /home.
    {
      id: 'products-group',
      label: t('nav.products'),
      icon: 'pi pi-tag',
      children: [
        {
          id: 'products',
          label: t('nav.products'),
          icon: 'pi pi-tag',
          description: t('nav.desc.products'),
          routerLink: '/products',
        },
        ...(session.isTenantAdmin()
          ? [
              {
                id: 'coin-rates',
                label: t('nav.coinRates'),
                icon: 'pi ki-coin',
                description: t('nav.desc.coinRates'),
                routerLink: '/products/coins',
              },
            ]
          : []),
      ],
    },
    {
      id: 'kiosk',
      label: t('nav.kiosk'),
      icon: 'pi pi-qrcode',
      description: t('nav.desc.kiosk'),
      routerLink: '/kiosk',
    },
    // Store-management block — TenantAdmin and StockOfficer only. It sits directly under the kiosk
    // because that is the order of the day: stock arrives and is transferred, counted and dressed
    // for sale before anything can be rung up.
    // Module-gated items render locked when the plan lacks the module — mirrors the backend
    // ModuleGateBehaviour so users never click into a "module not enabled" error.
    ...(session.canManageStore()
      ? [
          {
            id: 'transfers',
            label: t('nav.transfers'),
            icon: 'pi pi-arrow-right-arrow-left',
            description: t('nav.desc.transfers'),
            routerLink: '/transfers',
          },
          {
            id: 'inventory',
            label: t('nav.inventory'),
            icon: 'pi pi-wifi',
            description: t('nav.desc.inventory'),
            routerLink: '/inventory',
            ...(session.hasModule('Rfid') ? {} : LOCKED),
          },
          {
            id: 'ai-studio',
            label: t('nav.aiStudio'),
            icon: 'pi pi-sparkles',
            description: t('nav.desc.aiStudio'),
            routerLink: '/ai-studio',
            ...(session.hasModule('AiStudio') ? {} : LOCKED),
          },
          {
            id: 'e-invoice',
            label: t('nav.eInvoice'),
            icon: 'pi pi-file-edit',
            description: t('nav.desc.eInvoice'),
            ...NOT_BUILT,
          },
          {
            id: 'e-commerce',
            label: t('nav.eCommerce'),
            icon: 'pi pi-shopping-cart',
            description: t('nav.desc.eCommerce'),
            ...NOT_BUILT,
          },
        ]
      : []),
    // Beside Ürünler rather than under Kasa: it counts the shelves as well as the drawers, and a
    // screen answering "mağazada kaç gram altınım var" filed under a drawer heading reads as though
    // it were only about the çekmece.
    //
    // Admin only, matching the endpoint. Drawn for a seller it would be a row that bounces them, and
    // a menu that lists what an account cannot open is a menu it stops reading.
    ...(session.isTenantAdmin()
      ? [
          {
            id: 'my-assets',
            label: t('nav.myAssets'),
            icon: 'pi pi-wallet',
            description: t('nav.desc.myAssets'),
            routerLink: '/assets',
          },
        ]
      : []),
    // Ringing up a sale is the job; everything below is a look back at it or the ledger it feeds.
    {
      id: 'pos',
      label: t('nav.pos'),
      icon: 'pi pi-shopping-cart',
      description: t('nav.desc.pos'),
      routerLink: '/pos',
    },
    {
      id: 'sales',
      label: t('nav.sales'),
      icon: 'pi pi-receipt',
      description: t('nav.desc.sales'),
      routerLink: '/sales',
    },
    // What the day took AND what it earned, on one row, because they are one question asked twice
    // over the same documents. They used to be two: the takings any role could reach, and a profit
    // report that shipped with no menu entry at all and so was never opened once.
    {
      id: 'day-summary',
      label: t('nav.daySummary'),
      icon: 'pi pi-chart-bar',
      description: t('nav.desc.daySummary'),
      routerLink: '/sales/summary',
    },
    // Three customer rows under one heading. Grouping is not cosmetic here: this list ran to
    // fourteen top-level rows, which on a phone is a sidebar nobody reaches the bottom of.
    {
      id: 'customers-group',
      label: t('nav.customersGroup'),
      icon: 'pi pi-users',
      children: [
        {
          id: 'customers',
          label: t('nav.customers'),
          icon: 'pi pi-users',
          description: t('nav.desc.customers'),
          routerLink: '/customers',
        },
        {
          id: 'customer-balances',
          label: t('nav.currentAccounts'),
          icon: 'pi pi-wallet',
          description: t('nav.desc.currentAccounts'),
          routerLink: '/customers/balances',
        },
        {
          id: 'customer-tags',
          label: t('nav.customerTags'),
          icon: 'pi pi-tags',
          description: t('nav.desc.customerTags'),
          routerLink: '/customers/tags',
        },
      ],
    },
    {
      id: 'vault-group',
      label: t('nav.vaultGroup'),
      icon: 'pi pi-inbox',
      children: [
        {
          id: 'my-vault',
          label: t('nav.myVaults'),
          icon: 'pi pi-inbox',
          description: t('nav.desc.myVaults'),
          routerLink: '/my-vault',
        },
        {
          id: 'vault-transfers',
          label: t('nav.vaultTransfers'),
          icon: 'pi pi-arrows-h',
          description: t('nav.desc.vaultTransfers'),
          routerLink: '/my-vault/transfers',
        },
        {
          id: 'vault-counts',
          label: t('nav.vaultCounts'),
          icon: 'pi pi-check-square',
          description: t('nav.desc.vaultCounts'),
          routerLink: '/my-vault/counts',
        },
        // What the drawers cost and what they are worth. Gated on the same predicate as the route's
        // own `adminGuard`, or the row would show a seller a link that bounces them to /home.
        ...(session.isTenantAdmin()
          ? [
              {
                id: 'vault-position',
                label: t('nav.vaultPosition'),
                icon: 'pi pi-chart-line',
                description: t('nav.desc.vaultPosition'),
                routerLink: '/my-vault/position',
              },
            ]
          : []),
      ],
    },
  ];

  // The bank, beside the drawers and not inside them. A bank account is a Vault in the model — one
  // carrying cost wherever money is kept — and it is not a kasa at the counter, which is the word this
  // group exists to keep separate. Admin-only by the same predicate as its route's `adminGuard`, or
  // the group would show a seller links that bounce them to /home.
  if (session.isTenantAdmin()) {
    items.push({
      id: 'banking',
      label: t('nav.bankingGroup'),
      icon: 'pi pi-building-columns',
      children: [
        {
          id: 'bank-accounts',
          label: t('nav.bankAccounts'),
          icon: 'pi pi-building-columns',
          description: t('nav.desc.bankAccounts'),
          routerLink: '/bank/accounts',
        },
        {
          id: 'bank-card-commissions',
          label: t('nav.cardCommissions'),
          icon: 'pi pi-credit-card',
          description: t('nav.desc.cardCommissions'),
          routerLink: '/bank/card-commissions',
        },
      ],
    });
  }

  if (session.isTenantAdmin()) {
    items.push({
      id: 'admin',
      label: t('nav.management'),
      icon: 'pi pi-cog',
      children: [
        {
          id: 'admin-stores',
          label: t('nav.stores'),
          icon: 'pi pi-shop',
          description: t('nav.desc.stores'),
          routerLink: '/admin/stores',
        },
        {
          id: 'vault-manage',
          label: t('nav.vaultManagement'),
          icon: 'pi pi-inbox',
          description: t('nav.desc.vaultManagement'),
          routerLink: '/my-vault/manage',
        },
        // No "Raporlar" entry: the report is the TenantAdmin's landing page now, reached through
        // the first menu item, so a second link to it would point at where they already are.
        {
          id: 'admin-category-margins',
          label: t('nav.categoryMargins'),
          icon: 'pi pi-sliders-h',
          description: t('nav.desc.categoryMargins'),
          routerLink: '/admin/tenant-category-settings',
        },
        {
          id: 'admin-valuation',
          label: t('nav.valuationSettings'),
          icon: 'pi pi-percentage',
          description: t('nav.desc.valuationSettings'),
          routerLink: '/admin/valuation-settings',
        },
        {
          id: 'admin-subscription',
          label: t('nav.subscriptionInfo'),
          icon: 'pi pi-credit-card',
          description: t('nav.desc.subscriptionInfo'),
          routerLink: '/admin/subscription',
        },
        {
          id: 'admin-users',
          label: t('nav.userManagement'),
          icon: 'pi pi-users',
          description: t('nav.desc.userManagement'),
          routerLink: '/admin/users',
        },
        {
          id: 'admin-settings',
          label: t('nav.tenantSettings'),
          icon: 'pi pi-sliders-v',
          description: t('nav.desc.tenantSettings'),
          routerLink: '/admin/settings',
        },
      ],
    });
  }

  // SuperAdmin-only sections: AI Studio first, then platform tooling.
  if (session.isSuperAdmin()) {
    items.push(
      // AI Studio gets its own top-level group rather than more children under Platform Management.
      // Four entries is past the point where they read as a coherent product rather than a tail on a
      // list of unrelated platform tools — and the library link leaves /platform entirely.
      //
      // It sits ABOVE Platform Management because it is the curator's daily work: promoting looks,
      // tending the scene catalog, reading like rates. Everything below is occasional plumbing —
      // tenants, cache, plans — reached a few times a week at most. The menu should open on the job,
      // not on the tooling.
      {
        id: 'ai-studio-platform',
        label: t('nav.aiStudio'),
        icon: 'pi pi-sparkles',
        children: [
          {
            id: 'ai-studio-library',
            label: t('nav.aiStudioLibrary'),
            icon: 'pi pi-images',
            description: t('nav.desc.aiStudioLibrary'),
            routerLink: '/ai-studio/library',
          },
          {
            id: 'ai-studio-inspirations',
            label: t('nav.aiStudioInspirations'),
            icon: 'pi pi-star',
            description: t('nav.desc.aiStudioInspirations'),
            routerLink: '/platform/ai-studio-inspirations',
          },
          {
            id: 'ai-studio-directions',
            label: t('nav.aiStudioDirections'),
            icon: 'pi pi-palette',
            description: t('nav.desc.aiStudioDirections'),
            routerLink: '/platform/ai-studio-directions',
          },
          {
            id: 'ai-studio-stats',
            label: t('nav.aiStudioStats'),
            icon: 'pi pi-chart-bar',
            description: t('nav.desc.aiStudioStats'),
            routerLink: '/platform/ai-studio-stats',
          },
        ],
      },
      {
        id: 'platform',
        label: t('nav.platformManagement'),
        icon: 'pi pi-server',
        children: [
          {
            id: 'platform-dashboard',
            label: t('nav.dashboard'),
            icon: 'pi pi-chart-line',
            description: t('nav.desc.dashboard'),
            routerLink: '/platform/dashboard',
          },
          {
            id: 'platform-tenants',
            label: t('nav.tenantManagement'),
            icon: 'pi pi-building',
            description: t('nav.desc.tenantManagement'),
            routerLink: '/platform/tenants',
          },
          {
            id: 'platform-shortcode',
            label: t('nav.shortcodeUtility'),
            icon: 'pi pi-key',
            description: t('nav.desc.shortcodeUtility'),
            routerLink: '/platform/shortcode-utility',
          },
          {
            id: 'platform-cache',
            label: t('nav.cacheManagement'),
            icon: 'pi pi-database',
            description: t('nav.desc.cacheManagement'),
            routerLink: '/platform/cache',
          },
          {
            id: 'platform-users',
            label: t('nav.platformUsers'),
            icon: 'pi pi-users',
            description: t('nav.desc.platformUsers'),
            routerLink: '/platform/users',
          },
          {
            id: 'platform-plans',
            label: t('nav.subscriptionPlans'),
            icon: 'pi pi-id-card',
            description: t('nav.desc.subscriptionPlans'),
            routerLink: '/platform/subscription-plans',
          },
        ],
      },
    );
  }

  return items;
}

/** Every entry in the menu, group headers and their children alike, in one flat walk. */
export function* flatten(items: readonly NavItem[]): Generator<NavItem> {
  for (const item of items) {
    yield item;
    if (item.children) yield* flatten(item.children);
  }
}
