import { SessionStore } from '../../core/state';

export interface NavMenuItem {
  label: string;
  icon: string;
  routerLink?: string;
  children?: NavMenuItem[];
  expanded?: boolean; // For parent items collapse state
}

/**
 * Menu Items Factory - Returns navigation items with hierarchical structure
 */
export function getMenuItems(session: SessionStore): NavMenuItem[] {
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
  if (session.isAdmin()) {
    items.push({
      label: 'Yönetim',
      icon: 'pi pi-cog',
      expanded: false,
      children: [
        {
          label: 'Kategori Kar Marjları',
          icon: 'pi pi-percentage',
          routerLink: '/admin/tenant-category-settings',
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
