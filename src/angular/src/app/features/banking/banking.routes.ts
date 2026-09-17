import type { Routes } from '@angular/router';
import { recordIdParam } from '@shared/routing/record-id';

/**
 * The bank's own corner of the app.
 *
 * <p><b>Its own path rather than a child of `/my-vault`, and this is the whole point of the folder.</b>
 * A bank account is a `Vault` in the model — a lira at the bank and a lira in the çekmece are
 * the same holding on the same ledger, and that is load-bearing. It is not a <i>kasa</i> at the
 * counter: a çekmece is opened and counted, an account is read off a statement, and a jeweler
 * asked outright what the one had to do with the other. So the model keeps one entity and the app
 * keeps two words.</p>
 *
 * <p><b>No role guard here, and that is deliberate.</b> `adminGuard` rides the parent in `app.routes.ts`,
 * where every other admin-only area declares it; the real boundary is each endpoint's own policy —
 * `/api/BankAccounts/balances` is behind `TenantAdminPolicy` and an account's ledger is narrowed by
 * `VaultAccess`, which no route guard could answer for.</p>
 *
 * <p>No barrel import in this file — see the frontend rules: a lazy `*.routes.ts` that pulls one drags
 * the barrel's whole static closure into the initial chunk.</p>
 */
export const bankingRoutes: Routes = [
  { path: '', redirectTo: 'accounts', pathMatch: 'full' },
  {
    path: 'accounts',
    loadComponent: () => import('./accounts/bank-accounts').then((m) => m.BankAccounts),
    title: 'bankAccounts',
  },
  {
    // The same ledger the drawers use, under the address that says whose it is. One component, two
    // routes: a vault's history is a vault's history, and what differs is the word over it and where
    // "back" goes. `/my-vault/:id` keeps the drawers.
    path: 'accounts/:id',
    canMatch: [recordIdParam()],
    loadComponent: () =>
      import('@features/vaults/vault-movements/vault-movements').then((m) => m.VaultMovements),
    title: 'bankMovements',
  },
  {
    path: 'card-commissions',
    loadComponent: () =>
      import('./card-commissions/card-commissions').then((m) => m.CardCommissions),
    title: 'cardCommissions',
  },
];
