import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';
import { LayoutComponent } from './shared/components/navigation/layout/layout';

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
    component: LayoutComponent,
    canActivate: [authGuard],
    children: [
      {
        path: 'home',
        loadComponent: () => import('./features/home/home').then((m) => m.Home),
        title: 'Ana Sayfa',
      },
      {
        path: 'product',
        loadComponent: () =>
          import('./features/product-detail/product-detail').then((m) => m.ProductDetail),
        title: 'Ürün Detayı',
      },
      // Admin routes - SuperAdmin only (lazy-loaded)
      {
        path: 'admin',
        loadChildren: () => import('./features/admin/admin.routes').then((m) => m.adminRoutes),
        title: 'Admin Paneli',
      },
    ],
  },
  // Catch-all: redirect unknown routes to landing
  { path: '**', redirectTo: '' },
];
