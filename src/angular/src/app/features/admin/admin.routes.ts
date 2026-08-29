import { Routes } from '@angular/router';

/**
 * Admin Module Routes - TenantAdmin only.
 * Guard (adminGuard) is applied at the loadChildren boundary in app.routes.ts.
 */
export const adminRoutes: Routes = [
  { path: '', redirectTo: 'stores', pathMatch: 'full' },
  {
    path: 'stores',
    loadComponent: () => import('@features/stores/store-list/store-list').then((m) => m.StoreList),
    title: 'stores',
  },
  {
    path: 'tenant-category-settings',
    loadComponent: () =>
      import('./tenant-category-settings/tenant-category-settings').then(
        (m) => m.TenantCategorySettings,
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
    path: 'bank-accounts',
    loadComponent: () =>
      import('./bank-accounts/bank-accounts').then((m) => m.BankAccounts),
    title: 'bankAccounts',
  },
  {
    path: 'card-commissions',
    loadComponent: () =>
      import('./card-commissions/card-commissions').then((m) => m.CardCommissions),
    title: 'cardCommissions',
  },
  {
    path: 'valuation-settings',
    loadComponent: () =>
      import('./valuation-settings/valuation-settings').then((m) => m.ValuationSettings),
    title: 'valuationSettings',
  },
  {
    path: 'settings',
    loadComponent: () =>
      import('@features/admin/tenant-settings/tenant-settings').then((m) => m.TenantSettings),
    title: 'tenantSettings',
  },
];
