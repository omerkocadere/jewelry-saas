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
 */
export const vaultsRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./my-vault/my-vault').then((m) => m.MyVault),
    title: 'myVaults',
  },
  {
    // Before `:id`, or "manage" is read as a vault id.
    path: 'manage',
    canMatch: [adminGuard],
    loadComponent: () => import('./vault-list/vault-list').then((m) => m.VaultList),
    title: 'vaultManagement',
  },
  {
    path: ':id',
    loadComponent: () => import('./vault-movements/vault-movements').then((m) => m.VaultMovements),
    title: 'vaultMovements',
  },
];
