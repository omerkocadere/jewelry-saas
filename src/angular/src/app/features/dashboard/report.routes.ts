import type { Routes } from '@angular/router';

/**
 * The owner's long-view reports, under `/reports`.
 *
 * No barrel import in this file: a lazy `*.routes.ts` that pulls one drags the barrel's whole static
 * closure into the initial chunk — see the frontend rules.
 *
 * `adminGuard` is applied at the `loadChildren` boundary in `app.routes.ts`, matching the endpoints'
 * own policy. The short form of both screens is the owner's panel at `/home`, which is not a route
 * here: `Home` branches on role and defers it.
 */
export const reportRoutes: Routes = [
  { path: '', redirectTo: 'sales', pathMatch: 'full' },
  {
    path: 'sales',
    loadComponent: () => import('./sales-analysis/sales-analysis').then((m) => m.SalesAnalysis),
    title: 'salesAnalysis',
  },
  {
    path: 'stock',
    loadComponent: () => import('./stock-report/stock-report').then((m) => m.StockReport),
    title: 'stockReport',
  },
];
