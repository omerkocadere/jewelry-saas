import { Routes } from '@angular/router';
import { AppShell } from '@core/layout/app-shell';
import { adminGuard } from './core/auth/admin.guard';
import { authGuard } from './core/auth/auth.guard';
import { canManageStoreGuard } from './core/auth/can-manage-store.guard';
import { guestGuard } from './core/auth/guest.guard';
import { registrationEnabledGuard } from './core/auth/registration-enabled.guard';
import { superAdminGuard } from './core/auth/super-admin.guard';
// All guards are CanMatchFn — evaluated before route matching and before lazy bundle download.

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
    canMatch: [guestGuard],
    title: 'login',
  },
  {
    path: 'register',
    loadComponent: () => import('./features/auth/register/register').then((m) => m.Register),
    canMatch: [registrationEnabledGuard, guestGuard],
    title: 'register',
  },
  // Landing page - public marketing page
  {
    path: 'landing',
    loadComponent: () => import('./features/landing/landing').then((m) => m.Landing),
    title: 'landing',
  },
  // Product detail - public route (QR code accessible)
  {
    path: 'product/:shortCode',
    loadComponent: () =>
      import('./features/products/product-detail/product-detail').then((m) => m.ProductDetail),
    title: 'productDetail',
  },
  // Short alias route: backend-generated QR codes encode /p/{shortCode}.
  // Redirect to the canonical /product/:shortCode route so printed QR codes continue to work.
  {
    path: 'p/:shortCode',
    redirectTo: 'product/:shortCode',
  },
  // Kiosk mode - full-screen barcode-scan product viewer (no AppShell)
  {
    path: 'kiosk',
    canMatch: [authGuard],
    loadComponent: () => import('./features/products/kiosk/kiosk').then((m) => m.Kiosk),
    title: 'kiosk',
  },

  // Authenticated routes (with layout wrapper)
  // canMatch: lazy child bundles are never downloaded for unauthenticated users
  {
    path: '',
    component: AppShell,
    canMatch: [authGuard],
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
      {
        path: 'ai-studio',
        canMatch: [canManageStoreGuard],
        loadChildren: () => import('./features/ai-studio/ai-studio.routes').then((m) => m.aiStudioRoutes),
      },
      {
        path: 'inventory',
        canMatch: [canManageStoreGuard],
        loadChildren: () =>
          import('./features/inventory/inventory.routes').then((m) => m.inventoryRoutes),
      },
      {
        path: 'transfers',
        canMatch: [canManageStoreGuard],
        loadComponent: () =>
          import('./features/transfers/transfer-list/transfer-list').then((m) => m.TransferList),
        title: 'transfers',
      },
      // Platform routes - SuperAdmin only
      // canMatch: bundle is never downloaded for non-SuperAdmin users
      {
        path: 'platform',
        canMatch: [superAdminGuard],
        loadChildren: () =>
          import('./features/platform/platform.routes').then((m) => m.platformRoutes),
      },
      // Admin routes - TenantAdmin only
      // canMatch: bundle is never downloaded for non-TenantAdmin users
      {
        path: 'admin',
        canMatch: [adminGuard],
        loadChildren: () => import('./features/admin/admin.routes').then((m) => m.adminRoutes),
      },
    ],
  },
  // Catch-all: redirect unknown routes to home
  { path: '**', redirectTo: 'home' },
];
