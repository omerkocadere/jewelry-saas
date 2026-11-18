import type { Routes } from '@angular/router';
import { recordIdParam } from '@shared/routing/record-id';

/**
 * No barrel import anywhere in this file. A lazy `*.routes.ts` that pulls one drags the barrel's
 * whole static closure into the initial chunk — see the frontend rules.
 *
 * No guard here either: `app.routes.ts` puts `canManageStoreGuard` on the `loadChildren` boundary,
 * so this chunk is never downloaded for a seller. The endpoints draw the same line — the owner and
 * the stock officer, reads included, because a purchase says what the tenant paid for its goods.
 */
export const stockPurchasesRoutes: Routes = [
  {
    path: '',
    loadComponent: () =>
      import('./stock-purchase-list/stock-purchase-list').then((m) => m.StockPurchaseList),
    title: 'stockPurchases',
  },
  {
    path: ':id',
    canMatch: [recordIdParam()],
    loadComponent: () =>
      import('./stock-purchase-detail/stock-purchase-detail').then((m) => m.StockPurchaseDetail),
    title: 'stockPurchaseDetail',
  },
];
