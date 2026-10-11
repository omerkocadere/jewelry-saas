import type { Routes } from '@angular/router';
import { adminGuard } from '@core/auth/admin.guard';
import { recordIdParam } from '@shared/routing/record-id';

/**
 * No barrel import anywhere in this file. A lazy `*.routes.ts` that pulls one drags the barrel's
 * whole static closure into the initial chunk — see the frontend rules; the measurement there is
 * 96.9 kB → 548.6 kB from a single guard import. The guard below is imported from its own file for
 * exactly that reason.
 *
 * No guard on the drawer screens themselves: every tenant role reaches them, which is the same line
 * the backend draws. Which drawers a seller actually sees is settled server-side by `Vault.WorkedBy`
 * — their store's kasa plus what `VaultUser` assigns them, a many-to-many that cannot ride in a
 * claim, so no route guard could answer it anyway. That covers transfers and counts too: who may
 * start, accept or count is decided by that same rule, which a route cannot read. A transfer has no
 * page of its own — it opens as a dialog on the list, named by `?detail=`.
 */
export const vaultsRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./my-vault/my-vault').then((m) => m.MyVault),
    title: 'myVaults',
  },
  {
    // Every literal path goes before `:id`, or it is read as a vault id.
    path: 'manage',
    canMatch: [adminGuard],
    loadComponent: () => import('./vault-list/vault-list').then((m) => m.VaultList),
    title: 'vaultManagement',
  },
  {
    path: 'transfers',
    loadComponent: () =>
      import('./transfers/transfer-list/transfer-list').then((m) => m.TransferList),
    title: 'vaultTransfers',
  },
  {
    path: 'counts',
    loadComponent: () => import('./counts/count-screen/count-screen').then((m) => m.CountScreen),
    title: 'vaultCounts',
  },
  {
    // The history of every drawer the reader may work — the same screen as `:id`, with no id.
    path: 'all',
    loadComponent: () => import('./vault-movements/vault-movements').then((m) => m.VaultMovements),
    title: 'vaultMovementsAll',
  },
  {
    path: ':id',
    canMatch: [recordIdParam()],
    loadComponent: () => import('./vault-movements/vault-movements').then((m) => m.VaultMovements),
    title: 'vaultMovements',
  },
];
