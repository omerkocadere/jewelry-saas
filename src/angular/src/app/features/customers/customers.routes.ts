import type { Routes } from '@angular/router';

/**
 * No barrel import anywhere in this file. A lazy `*.routes.ts` that pulls one drags the barrel's
 * whole static closure into the initial chunk — see the frontend rules; the measurement there is
 * 96.9 kB → 548.6 kB from a single guard import.
 *
 * No guard either: every tenant role reaches these screens, which is the same line the backend
 * draws. The seller at the counter is usually StoreStaff, and a customer list they cannot open is
 * a customer list that does not exist.
 */
export const customersRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./customer-list/customer-list').then((m) => m.CustomerList),
    title: 'customers',
  },
  {
    // Before `:id`, or "balances" is read as a customer id.
    path: 'balances',
    loadComponent: () => import('./balance-list/balance-list').then((m) => m.BalanceList),
    title: 'currentAccounts',
  },
  {
    // Before `:id`, for the same reason as `balances` above.
    path: 'tags',
    loadComponent: () => import('./customer-tags/customer-tags').then((m) => m.CustomerTags),
    title: 'customerTags',
  },
  {
    path: ':id',
    loadComponent: () => import('./customer-detail/customer-detail').then((m) => m.CustomerDetail),
    title: 'customerDetail',
  },
  {
    path: ':id/statement',
    loadComponent: () =>
      import('./customer-statement/customer-statement').then((m) => m.CustomerStatement),
    title: 'statement',
  },
];
