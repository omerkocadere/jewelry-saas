import type { Routes } from '@angular/router';
import { recordIdParam } from '@shared/routing/record-id';

/**
 * No barrel import anywhere in this file. A lazy `*.routes.ts` that pulls one drags the barrel's
 * whole static closure into the initial chunk — see the frontend rules; the measurement there is
 * 96.9 kB → 548.6 kB from a single guard import.
 *
 * No role guard either: every tenant role reaches these screens, which is the same line the backend
 * draws — it is the server that answers "not found" for a supplier's card to a seller. The seller at
 * the counter is usually StoreStaff, and a card they cannot open is a card that does not exist.
 *
 * The lists of cards are not here: `/customers` and `/suppliers` are two doors onto one component
 * and are declared in `app.routes.ts`, the second behind its own guard.
 */
export const counterpartiesRoutes: Routes = [
  {
    path: 'balances',
    loadComponent: () => import('./balance-list/balance-list').then((m) => m.BalanceList),
    title: 'currentAccounts',
  },
  {
    path: 'tags',
    loadComponent: () =>
      import('./counterparty-tags/counterparty-tags').then((m) => m.CounterpartyTags),
    title: 'counterpartyTags',
  },
  {
    path: ':id',
    canMatch: [recordIdParam()],
    loadComponent: () =>
      import('./counterparty-detail/counterparty-detail').then((m) => m.CounterpartyDetail),
    title: 'counterpartyDetail',
  },
  {
    path: ':id/statement',
    canMatch: [recordIdParam()],
    loadComponent: () =>
      import('./counterparty-statement/counterparty-statement').then(
        (m) => m.CounterpartyStatement,
      ),
    title: 'statement',
  },
];
