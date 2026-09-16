import { Routes } from '@angular/router';
import { adminGuard } from '@core/auth/admin.guard';

/**
 * Product feature routes, under `/products`.
 *
 * No barrel import in this file. A lazy `*.routes.ts` that pulls one drags the barrel's whole static
 * closure into the initial chunk — see the frontend rules — so `adminGuard` comes from its own file.
 */
export const productRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./product-list/product-list').then((m) => m.ProductList),
    title: 'products',
  },
  {
    // The shop's sarrafiye multipliers. Filed under Ürünler rather than under Değerleme Ayarları
    // because a coin is a thing the shop stocks and sells, and the jeweler looks for it where the
    // rest of the stock lives.
    //
    // `adminGuard` mirrors the endpoint's TenantAdmin policy — the real boundary is that policy;
    // this only keeps a seller from being bounced by it after the chunk has downloaded.
    path: 'coins',
    canMatch: [adminGuard],
    loadComponent: () => import('./coin-rates/coin-rates').then((m) => m.CoinRates),
    title: 'coinRates',
  },
  {
    path: 'trash',
    loadComponent: () => import('./product-trash/products-trash').then((m) => m.ProductTrash),
    title: 'productTrash',
  },
];
