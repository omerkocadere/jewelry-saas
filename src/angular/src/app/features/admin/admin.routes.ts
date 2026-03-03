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
        path: 'stores',
        loadChildren: () => import('@features/stores/store.routes').then((m) => m.storeRoutes),
        title: 'stores',
      },
      {
        path: 'reports',
        loadComponent: () => import('@features/admin/reports/reports').then((m) => m.Reports),
        title: 'reports',
      },
      {
        path: 'tenant-category-settings',
        loadComponent: () =>
          import('./tenant-category-settings/tenant-category-settings').then(
            (m) => m.TenantCategorySettingsComponent,
          ),
        title: 'categoryMargins',
      },
      {
        path: 'subscription',
        loadComponent: () =>
          import('@features/admin/subscription/subscription-view/subscription-view').then(
            (m) => m.SubscriptionView,
          ),
        title: 'subscriptionInfo',
      },
      {
        path: 'users',
        loadComponent: () =>
          import('@features/admin/user-management/user-management').then((m) => m.UserManagement),
        title: 'userManagement',
      },
    ],
  },
];
