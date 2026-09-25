import { Routes } from '@angular/router';

/**
 * Product feature routes, under `/products`.
 *
 * No barrel import in this file. A lazy `*.routes.ts` that pulls one drags the barrel's whole static
 * closure into the initial chunk — see the frontend rules.
 */
export const productRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./product-list/product-list').then((m) => m.ProductList),
    title: 'products',
  },
  {
    path: 'trash',
    loadComponent: () => import('./product-trash/products-trash').then((m) => m.ProductTrash),
    title: 'productTrash',
  },
];
