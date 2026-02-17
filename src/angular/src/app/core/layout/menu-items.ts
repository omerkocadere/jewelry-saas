import { SessionStore } from '../../core/state';
import { SubscriptionStore } from '../../core/state/subscription.store';

export interface NavMenuItem {
  label: string;
  icon: string;
  routerLink?: string;
  children?: NavMenuItem[];
  expanded?: boolean; // For parent items collapse state
}

/**
 * Menu Items Factory - Returns navigation items with hierarchical structure
 *
 * @param session - User session information
 * @param subscription - Subscription status information
 *
 * CRITICAL: PaymentOnly users (inactive subscription) should NOT see navigation menu.
 * They should be automatically redirected to payment page by interceptor.
 * This filtering is defensive programming - interceptor should handle primary blocking.
 */
export function getMenuItems(
  session: SessionStore,
  subscription: SubscriptionStore,
): NavMenuItem[] {
  // PaymentOnly users: Return empty menu (they should be at /subscription/payment anyway)
  if (subscription.isPaymentOnly()) {
    return [];
  }

  const items: NavMenuItem[] = [
    {
      label: 'Ana Sayfa',
      icon: 'pi pi-home',
      routerLink: '/home',
    },
    {
      label: 'Ürünler',
      icon: 'pi pi-box',
      routerLink: '/products',
    },
  ];

  // Tenant Management menu for Admin role (with nested children)
  if (session.isTenantAdmin()) {
    items.push({
      label: 'Yönetim',
      icon: 'pi pi-cog',
      expanded: false,
      children: [
        {
          label: 'Mağazalar',
          icon: 'pi pi-building',
          routerLink: '/admin/stores',
        },
        {
          label: 'Raporlar',
          icon: 'pi pi-chart-bar',
          routerLink: '/admin/reports',
        },
        {
          label: 'Kategori Kar Marjları',
          icon: 'pi pi-percentage',
          routerLink: '/admin/tenant-category-settings',
        },
        {
          label: 'Abonelik Bilgileri',
          icon: 'pi pi-credit-card',
          routerLink: '/admin/subscription',
        },
        {
          label: 'Kullanıcı Yönetimi',
          icon: 'pi pi-users',
          routerLink: '/admin/users',
        },
      ],
    });
  }

  // Platform Management menu for SuperAdmin only (with nested children)
  if (session.isSuperAdmin()) {
    items.push({
      label: 'Platform Yönetimi',
      icon: 'pi pi-cog',
      expanded: false,
      children: [
        {
          label: 'Dashboard',
          icon: 'pi pi-chart-line',
          routerLink: '/platform/dashboard',
        },
        {
          label: 'Tenant Yönetimi',
          icon: 'pi pi-building',
          routerLink: '/platform/tenants',
        },
        {
          label: 'ShortCode Utility',
          icon: 'pi pi-key',
          routerLink: '/platform/shortcode-utility',
        },
      ],
    });
  }

  return items;
}
