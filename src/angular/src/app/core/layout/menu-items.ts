import type { TranslateFn } from '@core/i18n';
import { SessionStore, SubscriptionStore } from '@core/state';

export interface NavMenuItem {
  label: string;
  icon: string;
  description?: string;
  routerLink?: string;
  children?: NavMenuItem[];
  /**
   * Stable key for tracking expanded state (must not change with language).
   * Only parent items carry one — it's what AppShell.expandedKey holds.
   */
  key?: string;
  /** When true the feature itself is not live yet: rendered dimmed and `aria-disabled`, with
   *  {@link unavailableReason} as the tooltip and accessible name. No badge is drawn — the reason
   *  text carries it, so the collapsed rail and touch (no hover) are covered too. */
  disabled?: boolean;
  /** When true the module is not in the tenant's plan: rendered non-clickable with a lock icon (upsell cue). */
  locked?: boolean;
  /** Why a `disabled`/`locked` item can't be opened. Written by {@link decorate}; feeds both the
   *  tooltip and the accessible name, so the two cannot disagree. */
  unavailableReason?: string;
  /** Notification count rendered as a right-aligned badge. Both badge fields are written by
   *  {@link decorate}, never by the factory itself. */
  badgeCount?: number;
  /** Screen-reader text for `badgeCount` — see {@link NavBadge.ariaLabel}. */
  badgeAriaLabel?: string;
}

/**
 * One set or the other, never both. The active row deliberately has no hover shade: clicking always
 * hovers, and the second shade lands ~13 frames later, which reads as a flicker.
 */
export const NAV_ROW_IDLE = 'hover:bg-emphasis transition-colors';

export const NAV_ROW_ACTIVE =
  'bg-highlight text-accent-primary font-bold relative after:absolute after:inset-y-1.5 after:left-0 after:w-1 after:bg-accent-primary after:rounded-r-md';

/** A notification count to hang off a menu item, addressed by that item's `routerLink`. */
export interface NavBadge {
  count: number;
  /**
   * Screen-reader text for the count. The badge renders a bare number, which says nothing about what
   * it counts — and on the collapsed rail it degrades to a coloured dot with no number at all.
   * Supplied by the caller rather than derived here, so the wording can stay specific to whatever
   * source populated the badge.
   */
  ariaLabel: string;
}

/**
 * Fills in everything the factory above deliberately doesn't know: the caller's badges (matched on
 * `routerLink`) and the reason a `disabled`/`locked` row can't be opened.
 *
 * Both are a single pass at the end rather than lookups inside the factory. That way the factory
 * never names an individual feature — adding a second badge source is a change in the caller alone,
 * which is what its doc claimed while it was in fact reading one hardcoded `'transfers'` key — and
 * the unavailable reason is resolved once per build instead of twice per row per change detection
 * (the template used to call a method for the tooltip and again for the `aria-label`).
 *
 * One walk, not two: the two concerns are independent but the traversal isn't, and a second
 * recursion over the same tree is the kind of thing that silently stops matching the first.
 *
 * `disabled` (not built yet) outranks `locked` (not in the tenant's plan).
 *
 * Mutates in place: every item was constructed fresh a few lines above, so there is nothing shared
 * to copy defensively away from.
 */
function decorate(items: NavMenuItem[], badges: Record<string, NavBadge>, t: TranslateFn): void {
  for (const item of items) {
    const badge = item.routerLink ? badges[item.routerLink] : undefined;
    if (badge) {
      item.badgeCount = badge.count;
      item.badgeAriaLabel = badge.ariaLabel;
    }

    if (item.disabled || item.locked) {
      item.unavailableReason = item.disabled ? t('nav.inactive') : t('nav.moduleLocked');
    }

    if (item.children) {
      decorate(item.children, badges, t);
    }
  }
}

/**
 * Menu Items Factory - Returns navigation items with hierarchical structure
 *
 * @param session - User session information
 * @param subscription - Subscription status information
 * @param t - Translation function from injectT()
 * @param badges - Optional map of routerLink → {@link NavBadge}; any menu item whose `routerLink`
 *   has an entry renders a badge. Add new badge sources in AppShell.menuBadges — no changes needed
 *   here.
 *
 * CRITICAL: PaymentOnly users (inactive subscription) should NOT see navigation menu.
 * They should be automatically redirected to payment page by interceptor.
 * This filtering is defensive programming - interceptor should handle primary blocking.
 */
export function getMenuItems(
  session: SessionStore,
  subscription: SubscriptionStore,
  t: TranslateFn,
  badges: Record<string, NavBadge> = {},
): NavMenuItem[] {
  // PaymentOnly users: Return empty menu (they should be at /subscription/payment anyway)
  if (subscription.isPaymentOnly()) {
    return [];
  }

  const items: NavMenuItem[] = [
    {
      label: t('nav.home'),
      icon: 'pi pi-home',
      routerLink: '/home',
    },
    {
      label: t('nav.products'),
      icon: 'pi pi-tag',
      description: t('nav.desc.products'),
      routerLink: '/products',
    },
    {
      label: t('nav.kiosk'),
      icon: 'pi pi-qrcode',
      description: t('nav.desc.kiosk'),
      routerLink: '/kiosk',
    },
    // Store-management block — TenantAdmin and StockOfficer only. It sits directly under the kiosk
    // because that is the order of the day: stock arrives and is transferred, counted and dressed
    // for sale before anything can be rung up.
    // Module-gated items render locked (non-clickable, lock icon) when the plan lacks the module —
    // mirrors the backend ModuleGateBehaviour so users never click into a "module not enabled" error.
    ...(session.canManageStore()
      ? [
          {
            label: t('nav.transfers'),
            icon: 'pi pi-arrow-right-arrow-left',
            description: t('nav.desc.transfers'),
            routerLink: '/transfers',
          },
          {
            label: t('nav.inventory'),
            icon: 'pi pi-wifi',
            description: t('nav.desc.inventory'),
            routerLink: '/inventory',
            locked: !session.hasModule('Rfid'),
          },
          {
            label: t('nav.aiStudio'),
            icon: 'pi pi-sparkles',
            description: t('nav.desc.aiStudio'),
            routerLink: '/ai-studio',
            locked: !session.hasModule('AiStudio'),
          },
          {
            label: t('nav.eInvoice'),
            icon: 'pi pi-file-edit',
            description: t('nav.desc.eInvoice'),
            disabled: true,
          },
          {
            label: t('nav.eCommerce'),
            icon: 'pi pi-shopping-cart',
            description: t('nav.desc.eCommerce'),
            disabled: true,
          },
        ]
      : []),
    // Ringing up a sale is the job; everything below is a look back at it or the ledger it feeds.
    {
      label: t('nav.pos'),
      icon: 'pi pi-shopping-cart',
      description: t('nav.desc.pos'),
      routerLink: '/pos',
    },
    {
      label: t('nav.sales'),
      icon: 'pi pi-receipt',
      description: t('nav.desc.sales'),
      routerLink: '/sales',
    },
    {
      label: t('nav.salesSummary'),
      icon: 'pi pi-chart-bar',
      description: t('nav.desc.salesSummary'),
      routerLink: '/sales/summary',
    },
    {
      label: t('nav.customers'),
      icon: 'pi pi-users',
      description: t('nav.desc.customers'),
      routerLink: '/customers',
    },
    {
      label: t('nav.currentAccounts'),
      icon: 'pi pi-wallet',
      description: t('nav.desc.currentAccounts'),
      routerLink: '/customers/balances',
    },
    {
      label: t('nav.customerTags'),
      icon: 'pi pi-tags',
      description: t('nav.desc.customerTags'),
      routerLink: '/customers/tags',
    },
    {
      label: t('nav.myVaults'),
      icon: 'pi pi-inbox',
      description: t('nav.desc.myVaults'),
      routerLink: '/my-vault',
    },
    {
      label: t('nav.vaultTransfers'),
      icon: 'pi pi-arrows-h',
      description: t('nav.desc.vaultTransfers'),
      routerLink: '/my-vault/transfers',
    },
    {
      label: t('nav.vaultCounts'),
      icon: 'pi pi-check-square',
      description: t('nav.desc.vaultCounts'),
      routerLink: '/my-vault/counts',
    },
  ];

  // Tenant Management menu for Admin role (with nested children)
  if (session.isTenantAdmin()) {
    items.push({
      label: t('nav.management'),
      icon: 'pi pi-cog',
      key: 'admin',
      children: [
        {
          label: t('nav.stores'),
          icon: 'pi pi-shop',
          description: t('nav.desc.stores'),
          routerLink: '/admin/stores',
        },
        {
          label: t('nav.vaultManagement'),
          icon: 'pi pi-inbox',
          description: t('nav.desc.vaultManagement'),
          routerLink: '/my-vault/manage',
        },
        // No "Raporlar" entry: the report is the TenantAdmin's landing page now, reached through
        // the first menu item, so a second link to it would just point at where they already are.
        {
          label: t('nav.categoryMargins'),
          icon: 'pi pi-sliders-h',
          description: t('nav.desc.categoryMargins'),
          routerLink: '/admin/tenant-category-settings',
        },
        {
          label: t('nav.valuationSettings'),
          icon: 'pi pi-percentage',
          description: t('nav.desc.valuationSettings'),
          routerLink: '/admin/valuation-settings',
        },
        {
          label: t('nav.subscriptionInfo'),
          icon: 'pi pi-credit-card',
          description: t('nav.desc.subscriptionInfo'),
          routerLink: '/admin/subscription',
        },
        {
          label: t('nav.userManagement'),
          icon: 'pi pi-users',
          description: t('nav.desc.userManagement'),
          routerLink: '/admin/users',
        },
        {
          label: t('nav.bankAccounts'),
          icon: 'pi pi-building-columns',
          description: t('nav.desc.bankAccounts'),
          routerLink: '/admin/bank-accounts',
        },
        {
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
        label: t('nav.aiStudio'),
        icon: 'pi pi-sparkles',
        key: 'ai-studio',
        children: [
          {
            label: t('nav.aiStudioLibrary'),
            icon: 'pi pi-images',
            description: t('nav.desc.aiStudioLibrary'),
            routerLink: '/ai-studio/library',
          },
          {
            label: t('nav.aiStudioInspirations'),
            icon: 'pi pi-star',
            description: t('nav.desc.aiStudioInspirations'),
            routerLink: '/platform/ai-studio-inspirations',
          },
          {
            label: t('nav.aiStudioDirections'),
            icon: 'pi pi-palette',
            description: t('nav.desc.aiStudioDirections'),
            routerLink: '/platform/ai-studio-directions',
          },
          {
            label: t('nav.aiStudioStats'),
            icon: 'pi pi-chart-bar',
            description: t('nav.desc.aiStudioStats'),
            routerLink: '/platform/ai-studio-stats',
          },
        ],
      },
      {
        label: t('nav.platformManagement'),
        icon: 'pi pi-cog',
        key: 'platform',
        children: [
          {
            label: t('nav.dashboard'),
            icon: 'pi pi-chart-line',
            description: t('nav.desc.dashboard'),
            routerLink: '/platform/dashboard',
          },
          {
            label: t('nav.tenantManagement'),
            icon: 'pi pi-building',
            description: t('nav.desc.tenantManagement'),
            routerLink: '/platform/tenants',
          },
          {
            label: t('nav.shortcodeUtility'),
            icon: 'pi pi-key',
            description: t('nav.desc.shortcodeUtility'),
            routerLink: '/platform/shortcode-utility',
          },
          {
            label: t('nav.cacheManagement'),
            icon: 'pi pi-server',
            description: t('nav.desc.cacheManagement'),
            routerLink: '/platform/cache',
          },
          {
            label: t('nav.platformUsers'),
            icon: 'pi pi-users',
            description: t('nav.desc.platformUsers'),
            routerLink: '/platform/users',
          },
          {
            label: t('nav.subscriptionPlans'),
            icon: 'pi pi-id-card',
            description: t('nav.desc.subscriptionPlans'),
            routerLink: '/platform/subscription-plans',
          },
        ],
      },
    );
  }

  decorate(items, badges, t);
  return items;
}
