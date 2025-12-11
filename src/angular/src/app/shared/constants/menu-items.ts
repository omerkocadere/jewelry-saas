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
          routerLink: '/admin/dashboard',
        },
        {
          label: 'Tenant Yönetimi',
          icon: 'pi pi-building',
          routerLink: '/admin/tenants',
        },
      ],
    });
  }

  return items;
}

/**
 * Get user badge label based on roles
 * Used for displaying role badges in navigation
 */
export function getUserRoleBadge(session: SessionStore): string | null {
  if (session.isSuperAdmin()) {
    return 'Super Admin';
  }
  if (session.isAdmin()) {
    return 'Admin';
  }
  return null;
}
