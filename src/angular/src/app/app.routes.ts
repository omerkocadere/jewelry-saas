import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';

export const routes: Routes = [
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
  // Default route - redirect to home (authenticated users land here)
  { path: '', redirectTo: 'home', pathMatch: 'full' },
  // Catch-all: redirect unknown routes to home
  { path: '**', redirectTo: 'home' },
];
