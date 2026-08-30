import type { Routes } from '@angular/router';
// The guard's own file, never the @core/auth barrel: a barrel here drags its whole closure into
// the initial chunk — see the frontend rules.
import { adminGuard } from '@core/auth/admin.guard';

/**
 * No barrel import in this file. A lazy `*.routes.ts` that pulls one drags the barrel's whole static
 * closure into the initial chunk — see the frontend rules.
 *
 * No guard either: every tenant role rings up a sale, which is the same line the backend draws. Which
 * drawer a seller may move is settled server-side from `VaultUser`, a many-to-many assignment that
 * cannot ride in a claim, so no route guard could answer it. Cancelling is the one supervisor action
 * and it is a button inside the detail screen, gated by the endpoint's own policy.
 */
export const posRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./pos-screen/pos-screen').then((m) => m.PosScreen),
    title: 'pos',
  },
];

export const salesRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./sale-list/sale-list').then((m) => m.SaleList),
    title: 'sales',
  },
  {
    // Before `:id`, or "summary" is read as a document id.
    path: 'summary',
    loadComponent: () => import('./sales-summary/sales-summary').then((m) => m.SalesSummary),
    title: 'salesSummary',
  },
  {
    // Before `:id`, for the same reason "summary" is. Admin-gated: the endpoint's policy is the
    // boundary, and the guard only stops a seller finding an empty screen where a 403 would land.
    path: 'profit',
    canMatch: [adminGuard],
    loadComponent: () => import('./profit-report/profit-report').then((m) => m.ProfitReport),
    title: 'profitReport',
  },
  {
    path: ':id',
    loadComponent: () => import('./sale-detail/sale-detail').then((m) => m.SaleDetail),
    title: 'saleDetail',
  },
];
