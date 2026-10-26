import { Routes } from '@angular/router';
import { adminGuard } from '@core/auth/admin.guard';
import { recordIdParam } from '@shared/routing/record-id';

/**
 * Sipariş Takip — the order list, entering and changing an order, and the owner's settings.
 * `tenantRoleGuard` and `moduleGuard('OrderTracking')` are applied at the loadChildren boundary in
 * app.routes.ts.
 *
 * Entering an order is a page, not a dialog: it is done on a phone at the counter, a step at a time. One
 * order in full is not a page at all — it opens in a drawer over the list, and `/order-tracking?order=`
 * is its address (`OrderList`).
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
    // The WhatsApp customers, read from their orders — every role, like the list.
    path: 'customers',
    loadComponent: () => import('./customer-list/customer-list').then((m) => m.CustomerList),
    title: 'orderTrackingCustomers',
  },
  {
    // The owner's report: the shop's turnover is on it, like the counter's reports — the endpoint's policy.
    path: 'reports',
    canMatch: [adminGuard],
    loadComponent: () => import('./reports/order-reports').then((m) => m.OrderReports),
    title: 'orderTrackingReports',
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
    path: ':id/edit',
    canMatch: [recordIdParam()],
    loadComponent: () => import('./order-entry/order-entry').then((m) => m.OrderEntry),
    title: 'orderTrackingEdit',
  },
];
