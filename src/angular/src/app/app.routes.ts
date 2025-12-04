import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';

export const routes: Routes = [
  // Public landing page - QR code showcase
  {
    path: '',
    pathMatch: 'full',
    loadComponent: () => import('./features/landing/landing').then((m) => m.Landing),
  },
  {
    path: 'login',
    loadComponent: () => import('./features/auth/login/login').then((m) => m.Login),
  },
  {
    path: 'register',
    loadComponent: () => import('./features/auth/register/register').then((m) => m.Register),
  },
  {
    path: 'home',
    canActivate: [authGuard],
    loadComponent: () => import('./features/home/home').then((m) => m.Home),
  },
  // Product detail - authenticated users (uses their own tenant)
  {
    path: 'product',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/product-detail/product-detail').then((m) => m.ProductDetail),
  },
  // Demo product - public showcase (uses demo tenant, TenantId=1)
  {
    path: 'demo',
    loadComponent: () =>
      import('./features/product-detail/product-detail').then((m) => m.ProductDetail),
    data: { demo: true },
  },
  // Admin routes - SuperAdmin only (lazy-loaded)
  {
    path: 'admin',
    loadChildren: () => import('./features/admin/admin.routes').then((m) => m.adminRoutes),
  },
  // Catch-all: redirect unknown routes to landing
  { path: '**', redirectTo: '' },
];
