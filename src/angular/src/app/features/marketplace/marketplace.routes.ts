import { Routes } from '@angular/router';

/**
 * Pazar Yeri Siparişlerim — the shop's online stores, one channel each. ikas is the first.
 * `moduleGuard('Marketplace')` is applied at the loadChildren boundary in app.routes.ts.
 */
export const marketplaceRoutes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'ikas' },
  {
    path: 'ikas',
    loadComponent: () => import('./ikas/ikas-orders').then((m) => m.IkasOrders),
    title: 'ikasOrders',
  },
];
