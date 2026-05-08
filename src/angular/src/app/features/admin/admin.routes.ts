import { Routes } from '@angular/router';

/**
 * Admin Module Routes - TenantAdmin only.
 * Guard (adminGuard) is applied at the loadChildren boundary in app.routes.ts.
 */
export const adminRoutes: Routes = [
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
  {
    path: 'settings',
    loadComponent: () =>
      import('@features/admin/tenant-settings/tenant-settings').then(
        (m) => m.TenantSettingsComponent,
      ),
    title: 'tenantSettings',
  },
];
