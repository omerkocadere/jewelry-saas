import { Routes } from '@angular/router';

/**
 * Pazar Yeri Siparişlerim — the tenant's online stores, one channel each. ikas is the first.
 * `tenantRoleGuard` and `moduleGuard('Marketplace')` are applied at the loadChildren boundary in
 * app.routes.ts.
 *
 * How those orders are invoiced is set where every invoice's settings are — /admin/invoicing, which a
 * tenant on any plan reaches.
 */
export const marketplaceRoutes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'ikas' },
  {
    path: 'ikas',
    loadComponent: () => import('./ikas/ikas-orders').then((m) => m.IkasOrders),
    title: 'ikasOrders',
  },
];
