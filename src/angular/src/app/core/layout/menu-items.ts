import type { TranslateFn } from '@core/i18n';
import { SessionStore } from '../../core/state';
import { SubscriptionStore } from '../../core/state/subscription.store';

export interface NavMenuItem {
  label: string;
  icon: string;
  description?: string;
  routerLink?: string;
  children?: NavMenuItem[];
  expanded?: boolean; // For parent items collapse state
  /** Stable key for tracking expanded state (must not change with language). */
  key?: string;
  /** When true the item is rendered as non-clickable with a "coming soon" badge. */
  disabled?: boolean;
  /** When true the module is not in the tenant's plan: rendered non-clickable with a lock icon (upsell cue). */
  locked?: boolean;
  /** Optional notification count rendered as a right-aligned badge (omitted when falsy). */
  badgeCount?: number;
}

export const NAV_ACTIVE_CLASS =
  'bg-surface-100 text-primary-800 font-bold relative after:absolute after:inset-y-1.5 after:left-0 after:w-1 after:bg-primary-600 after:rounded-r-md';

export function isNavItemExpanded(item: NavMenuItem, expandedItems: Set<string>): boolean {
  return item.key !== undefined && expandedItems.has(item.key);
}

/**
 * Menu Items Factory - Returns navigation items with hierarchical structure
 *
 * @param session - User session information
 * @param subscription - Subscription status information
 * @param t - Translation function from injectT()
 * @param badges - Optional map of routerLink → badge count; any menu item whose
 *   `routerLink` has a positive entry in this map will render a badge.
 *   Add new badge sources in AppShell.menuBadges — no changes needed here.
 *
 * CRITICAL: PaymentOnly users (inactive subscription) should NOT see navigation menu.
 * They should be automatically redirected to payment page by interceptor.
 * This filtering is defensive programming - interceptor should handle primary blocking.
 */
export function getMenuItems(
  session: SessionStore,
  subscription: SubscriptionStore,
  t: TranslateFn,
  badges: Record<string, number> = {},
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
  ];

  // Transfers — visible to TenantAdmin and StockOfficer
  if (session.canManageStore()) {
    items.push({
      label: t('nav.transfers'),
      icon: 'pi pi-arrow-right-arrow-left',
      description: t('nav.desc.transfers'),
      routerLink: '/transfers',
      badgeCount: (badges['transfers'] ?? 0) > 0 ? badges['transfers'] : undefined,
    });
  }

  // Inventory is restricted to TenantAdmin and StockOfficer.
  // Module-gated items render locked (non-clickable, lock icon) when the plan lacks the module —
  // mirrors the backend ModuleGateBehaviour so users never click into a "module not enabled" error.
  if (session.canManageStore()) {
    items.push(
      {
        label: t('nav.inventory'),
        icon: 'pi pi-wifi',
        description: t('nav.desc.inventory'),
        routerLink: '/inventory',
        locked: !session.hasModule('Rfid'),
      },
      // {
        // label: t('nav.aiStudio'),
        // icon: 'pi pi-sparkles',
        // description: t('nav.desc.aiStudio'),
        // routerLink: '/ai-studio',
        // locked: !session.hasModule('AiStudio'),
      // },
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
    );
  }

  // Tenant Management menu for Admin role (with nested children)
  if (session.isTenantAdmin()) {
    items.push({
      label: t('nav.management'),
      icon: 'pi pi-cog',
      key: 'admin',
      expanded: false,
      children: [
        {
          label: t('nav.stores'),
          icon: 'pi pi-shop',
          description: t('nav.desc.stores'),
          routerLink: '/admin/stores',
        },
        {
          label: t('nav.reports'),
          icon: 'pi pi-chart-bar',
          description: t('nav.desc.reports'),
          routerLink: '/admin/reports',
        },
        {
          label: t('nav.categoryMargins'),
          icon: 'pi pi-sliders-h',
          description: t('nav.desc.categoryMargins'),
          routerLink: '/admin/tenant-category-settings',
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
          label: t('nav.tenantSettings'),
          icon: 'pi pi-sliders-v',
          description: t('nav.desc.tenantSettings'),
          routerLink: '/admin/settings',
        },
      ],
    });
  }

  // Platform Management menu for SuperAdmin only (with nested children)
  if (session.isSuperAdmin()) {
    items.push({
      label: t('nav.platformManagement'),
      icon: 'pi pi-cog',
      key: 'platform',
      expanded: false,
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
        {
          label: t('nav.aiStudioScenes'),
          icon: 'pi pi-sparkles',
          description: t('nav.desc.aiStudioScenes'),
          routerLink: '/platform/ai-studio-scenes',
        },
        {
          label: t('nav.aiStudioStats'),
          icon: 'pi pi-chart-bar',
          description: t('nav.desc.aiStudioStats'),
          routerLink: '/platform/ai-studio-stats',
        },
      ],
    });
  }

  return items;
}
