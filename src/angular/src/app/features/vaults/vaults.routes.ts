import type { Routes } from '@angular/router';
import { adminGuard } from '@core/auth/admin.guard';

/**
 * No barrel import anywhere in this file. A lazy `*.routes.ts` that pulls one drags the barrel's
 * whole static closure into the initial chunk — see the frontend rules; the measurement there is
 * 96.9 kB → 548.6 kB from a single guard import. The guard below is imported from its own file for
 * exactly that reason.
 *
 * No guard on the drawer screens themselves: every tenant role reaches them, which is the same line
 * the backend draws. Which drawers a seller actually sees is settled server-side from `VaultUser` —
 * a many-to-many assignment that cannot ride in a claim, so no route guard could answer it anyway.
 * That covers transfers and counts too: who may start, accept or count is decided from that table,
 * and the tenant's own approval mode, neither of which a route can read.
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
    path: 'transfers/:id',
    loadComponent: () =>
      import('./transfers/transfer-detail/transfer-detail').then((m) => m.TransferDetail),
    title: 'vaultTransfer',
  },
  {
    // What every drawer holds, what it cost, and what it is worth — the one vault screen that is
    // admin-only, because a cost basis is the shop's margin seen from the other end.
    path: 'position',
    canMatch: [adminGuard],
    loadComponent: () =>
      import('./vault-position/vault-position').then((m) => m.VaultPosition),
    title: 'vaultPosition',
  },
  {
    path: 'counts',
    loadComponent: () => import('./counts/count-screen/count-screen').then((m) => m.CountScreen),
    title: 'vaultCounts',
  },
  {
    path: ':id',
    loadComponent: () => import('./vault-movements/vault-movements').then((m) => m.VaultMovements),
    title: 'vaultMovements',
  },
];
