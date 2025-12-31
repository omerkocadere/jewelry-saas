import { Routes } from '@angular/router';

/**
 * Product feature routes
 * Organized under /products namespace
 */
export const productRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./product-list').then((m) => m.ProductListComponent),
    title: 'Ürünler',
  },
  {
    path: 'trash',
    loadComponent: () =>
      import('./product-trash/products-trash').then((m) => m.ProductTrashComponent),
    title: 'Çöp Kutusu',
  },
  {
    path: ':shortCode',
    loadComponent: () => import('../product-detail/product-detail').then((m) => m.ProductDetail),
    title: 'Ürün Detayı',
  },
];
