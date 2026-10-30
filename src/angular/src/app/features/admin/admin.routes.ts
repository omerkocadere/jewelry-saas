import { Routes } from '@angular/router';
// By file, never through `@core/auth`: a barrel imported from a lazy routes file drags its whole
// closure into the initial chunk.
import { moduleGuard } from '@core/auth/module.guard';

/**
 * Admin Module Routes - TenantAdmin only.
 * Guard (adminGuard) is applied at the loadChildren boundary in app.routes.ts.
 *
 * Users and the subscription are the account itself and stay open on every plan — and so is how the
 * tenant invoices, which a counter's fiş and an online order share. The rest tune the counter and sit
 * in its group — after the plan-free screens, since the group's guard redirects rather than declines.
 * The stores are among them: a tenant that bought only the online orders keeps the one it was opened
 * with, for its users to belong to, and has no counter to put another on.
 */
export const adminRoutes: Routes = [
  // The first screen every plan has — the index may not be a counter screen, or its guard would bounce it.
  { path: '', redirectTo: 'subscription', pathMatch: 'full' },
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
  // How the tenant invoices — its fişler and its online orders alike, so on every plan, as the endpoints
  // are (`/api/Invoicing` belongs to no module).
  {
    path: 'invoicing',
    loadComponent: () =>
      import('@features/invoicing/invoicing-settings').then((m) => m.InvoicingSettings),
    title: 'invoicingSettings',
  },
  // The counter's settings — Core.
  {
    path: '',
    canMatch: [moduleGuard('Core')],
    children: [
      {
        path: 'stores',
        loadComponent: () =>
          import('@features/stores/store-list/store-list').then((m) => m.StoreList),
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
        path: 'valuation-settings',
        loadComponent: () =>
          import('./valuation-settings/valuation-settings').then((m) => m.ValuationSettings),
        title: 'valuationSettings',
      },
      {
        path: 'price-screens',
        loadComponent: () =>
          import('@features/price-screens/admin/price-screen-list').then((m) => m.PriceScreenList),
        title: 'priceScreens',
      },
      {
        path: 'settings',
        loadComponent: () =>
          import('@features/admin/tenant-settings/tenant-settings').then((m) => m.TenantSettings),
        title: 'tenantSettings',
      },
      // Cards that matched MASAK's freeze list, for the owner to decide. A counter's concern, so Core.
      {
        path: 'compliance',
        loadChildren: () =>
          import('@features/compliance/compliance.routes').then((m) => m.complianceRoutes),
      },
    ],
  },
];
