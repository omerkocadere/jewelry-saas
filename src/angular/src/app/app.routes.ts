import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';
import { AppShellComponent } from './core/layout';

export const routes: Routes = [
  // Public routes (no layout)
  {
    path: '',
    pathMatch: 'full',
    loadComponent: () => import('./features/landing/landing').then((m) => m.Landing),
    title: 'KuyumSmart',
  },
  {
    path: 'login',
    loadComponent: () => import('./features/auth/login/login').then((m) => m.Login),
    title: 'Giriş',
  },
  {
    path: 'register',
    loadComponent: () => import('./features/auth/register/register').then((m) => m.Register),
    title: 'Kayıt',
  },
  // Demo product - public showcase (uses demo tenant, TenantId=1)
  {
    path: 'demo',
    loadComponent: () =>
      import('./features/product-detail/product-detail').then((m) => m.ProductDetail),
    data: { demo: true },
    title: 'Demo Ürün',
  },

  // Authenticated routes (with layout wrapper)
  {
    path: '',
    component: AppShellComponent,
    canActivate: [authGuard],
    children: [
      {
        path: 'home',
        loadComponent: () => import('./features/home/home').then((m) => m.Home),
        title: 'Ana Sayfa',
      },
      {
        path: 'products',
        loadComponent: () =>
          import('./features/products/product-list').then((m) => m.ProductListComponent),
        title: 'Ürünler',
      },
      {
        path: 'products/trash',
        loadComponent: () =>
          import('./features/products/product-trash/products-trash').then((m) => m.ProductTrashComponent),
        title: 'Çöp Kutusu',
      },
      {
        path: 'product',
        loadComponent: () =>
          import('./features/product-detail/product-detail').then((m) => m.ProductDetail),
        title: 'Ürün Detayı',
      },
      // Platform routes - SuperAdmin only (lazy-loaded)
      {
        path: 'platform',
        loadChildren: () =>
          import('./features/platform/platform.routes').then((m) => m.platformRoutes),
      },
      // Admin routes - Tenant Admins (lazy-loaded)
      {
        path: 'admin',
        loadChildren: () => import('./features/admin/admin.routes').then((m) => m.adminRoutes),
      },
    ],
  },
  // Catch-all: redirect unknown routes to landing
  { path: '**', redirectTo: '' },
];
