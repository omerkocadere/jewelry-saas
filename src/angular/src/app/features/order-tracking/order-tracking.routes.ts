import { Routes } from '@angular/router';
import { adminGuard } from '@core/auth/admin.guard';

/**
 * Sipariş Takip — the order list, entering and changing an order, one order in full, and the owner's
 * settings. `tenantRoleGuard` and `moduleGuard('OrderTracking')` are applied at the loadChildren boundary in
 * app.routes.ts.
 *
 * Pages, not dialogs: an order is entered on a phone at the counter, a step at a time, and an order's own
 * address is a link the shop can open in a second tab beside the list.
 */
export const orderTrackingRoutes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    loadComponent: () => import('./order-list/order-list').then((m) => m.OrderList),
    title: 'orderTracking',
  },
  {
    path: 'new',
    loadComponent: () => import('./order-entry/order-entry').then((m) => m.OrderEntry),
    title: 'orderTrackingNew',
  },
  {
    // The catalogue and the panel's settings are the owner's — the endpoints' policy; the guard keeps a
    // seller from opening a page of refusals.
    path: 'settings',
    canMatch: [adminGuard],
    loadComponent: () => import('./order-settings/order-settings').then((m) => m.OrderSettings),
    title: 'orderTrackingSettings',
  },
  {
    path: ':id',
    loadComponent: () => import('./order-detail/order-detail').then((m) => m.OrderDetail),
    title: 'orderTrackingOrder',
  },
  {
    path: ':id/edit',
    loadComponent: () => import('./order-entry/order-entry').then((m) => m.OrderEntry),
    title: 'orderTrackingEdit',
  },
];
