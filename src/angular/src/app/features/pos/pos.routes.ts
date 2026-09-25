import type { Routes } from '@angular/router';
import { recordIdParam } from '@shared/routing/record-id';

/**
 * No barrel import in this file. A lazy `*.routes.ts` that pulls one drags the barrel's whole static
 * closure into the initial chunk — see the frontend rules.
 *
 * No role guard either: every tenant role rings up a sale, which is the same line the backend draws. Which
 * drawer a seller may move is settled server-side by `Vault.WorkedBy` — their store's kasa plus what
 * `VaultUser` assigns them, a many-to-many that cannot ride in a claim, so no route guard could
 * answer it. Cancelling is the one supervisor action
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
    loadComponent: () => import('./day-summary/day-summary').then((m) => m.DaySummary),
    title: 'daySummary',
  },
  {
    // The profit report was folded into the summary — one screen, because it was one question asked
    // twice over the same documents. Kept as a redirect rather than deleted: the route shipped, and
    // a bookmark or a link in someone's notes should land on the figures rather than on /home.
    path: 'profit',
    redirectTo: 'summary',
    pathMatch: 'full',
  },
  {
    path: ':id',
    canMatch: [recordIdParam()],
    loadComponent: () => import('./sale-detail/sale-detail').then((m) => m.SaleDetail),
    title: 'saleDetail',
  },
];
