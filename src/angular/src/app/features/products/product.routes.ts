import { Routes } from '@angular/router';

/**
 * Product feature routes
 * Organized under /products namespace
 */
export const productRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./product-list/product-list').then((m) => m.ProductList),
    title: 'products',
  },
  {
    path: 'trash',
    loadComponent: () =>
      import('./product-trash/products-trash').then((m) => m.ProductTrash),
    title: 'productTrash',
  },
];
