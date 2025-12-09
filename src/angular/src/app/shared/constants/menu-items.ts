import { SessionStore } from '../../core/auth/session.store';

export interface NavMenuItem {
  label: string;
  icon: string;
  routerLink: string;
}

/**
 * Menu Items Factory - Returns simple navigation items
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

  // Admin menu for SuperAdmin only
  if (session.isSuperAdmin()) {
    items.push({
      label: 'Yönetim',
      icon: 'pi pi-cog',
      routerLink: '/admin',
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
