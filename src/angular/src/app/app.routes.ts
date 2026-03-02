import { Routes } from '@angular/router';
import { AppShellComponent } from '@core/layout/app-shell';
import { authGuard } from './core/auth/auth.guard';
import { guestGuard } from './core/auth/guest.guard';

export const routes: Routes = [
  // Root: redirect to home; authGuard on the shell route handles unauthenticated users
  {
    path: '',
    pathMatch: 'full',
    redirectTo: 'home',
  },
  {
    path: 'login',
    loadComponent: () => import('./features/auth/login/login').then((m) => m.Login),
    canActivate: [guestGuard],
    title: 'login',
  },
  {
    path: 'register',
    loadComponent: () => import('./features/auth/register/register').then((m) => m.Register),
    canActivate: [guestGuard],
    title: 'register',
  },
  // Product detail - public route (QR code accessible)
  {
    path: 'product/:shortCode',
    loadComponent: () =>
      import('./features/products/product-detail/product-detail').then((m) => m.ProductDetail),
    title: 'productDetail',
  },
  // Demo product - public showcase (uses demo tenant, TenantId=1)
  {
    path: 'demo',
    loadComponent: () =>
      import('./features/products/product-detail/product-detail').then((m) => m.ProductDetail),
    data: { demo: true },
    title: 'demo',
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
        title: 'home',
      },
      {
        path: 'profile',
        loadComponent: () =>
          import('./features/user-profile/user-profile').then((m) => m.UserProfile),
        title: 'profile',
      },
      {
        path: 'payment',
        loadComponent: () =>
          import('./features/admin/subscription/payment/payment').then(
            (m) => m.SubscriptionPayment,
          ),
        title: 'payment',
      },
      {
        path: 'products',
        loadChildren: () =>
          import('./features/products/product.routes').then((m) => m.productRoutes),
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
