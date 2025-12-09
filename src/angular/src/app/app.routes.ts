import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';

export const routes: Routes = [
  // Public landing page - QR code showcase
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
  {
    path: 'home',
    canActivate: [authGuard],
    loadComponent: () => import('./features/home/home').then((m) => m.Home),
    title: 'Ana Sayfa',
  },
  // Product detail - authenticated users (uses their own tenant)
  {
    path: 'product',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/product-detail/product-detail').then((m) => m.ProductDetail),
    title: 'Ürün Detayı',
  },
  // Demo product - public showcase (uses demo tenant, TenantId=1)
  {
    path: 'demo',
    loadComponent: () =>
      import('./features/product-detail/product-detail').then((m) => m.ProductDetail),
    data: { demo: true },
    title: 'Demo Ürün',
  },
  // Admin routes - SuperAdmin only (lazy-loaded)
  {
    path: 'admin',
    loadChildren: () => import('./features/admin/admin.routes').then((m) => m.adminRoutes),
    title: 'Admin Paneli',
  },
  // Catch-all: redirect unknown routes to landing
  { path: '**', redirectTo: '' },
];
