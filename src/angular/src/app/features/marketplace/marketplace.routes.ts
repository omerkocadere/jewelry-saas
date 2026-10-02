import { Routes } from '@angular/router';
// By its own file, never the `@core/auth` barrel: a lazy routes file importing a barrel hoists its whole
// closure into the initial chunk.
import { adminGuard } from '@core/auth/admin.guard';

/**
 * Pazar Yeri Siparişlerim — the shop's online stores, one channel each. ikas is the first.
 * `tenantRoleGuard` and `moduleGuard('Marketplace')` are applied at the loadChildren boundary in
 * app.routes.ts.
 */
export const marketplaceRoutes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'ikas' },
  {
    path: 'ikas',
    loadComponent: () => import('./ikas/ikas-orders').then((m) => m.IkasOrders),
    title: 'ikasOrders',
  },
  // How the shop invoices its online orders — the owner's, as the endpoints are. Here rather than under
  // /admin, whose settings sit behind the counter's plan: a shop that bought only the online orders
  // invoices them too.
  {
    path: 'invoicing',
    canMatch: [adminGuard],
    loadComponent: () => import('./invoicing/invoicing-settings').then((m) => m.InvoicingSettings),
    title: 'invoicingSettings',
  },
];
