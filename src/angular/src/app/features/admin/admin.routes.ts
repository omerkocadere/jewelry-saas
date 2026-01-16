import { Routes } from '@angular/router';
import { adminGuard } from '@core/auth';

/**
 * Admin Module Routes - Tenant Admins only
 *
 * All routes in this module require Admin role (tenant-level).
 * Guard is applied at parent level for all child routes.
 */
export const adminRoutes: Routes = [
  {
    path: '',
    canActivate: [adminGuard],
    children: [
      {
        path: 'tenant-category-settings',
        loadComponent: () =>
          import('./tenant-category-settings/tenant-category-settings').then(
            (m) => m.TenantCategorySettingsComponent
          ),
        title: 'Kategori Kar Marjları',
      },
      {
        path: 'subscription',
        loadComponent: () =>
          import('./tenant-subscription/tenant-subscription').then((m) => m.TenantSubscription),
        title: 'Abonelik Bilgileri',
      },
      {
        path: 'users',
        loadComponent: () =>
          import('@shared/components/user-management/user-management').then(
            (m) => m.UserManagement
          ),
        title: 'Kullanıcı Yönetimi',
      },
    ],
  },
];
