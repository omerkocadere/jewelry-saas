import { Routes } from '@angular/router';
import { superAdminGuard } from '@core/auth';

/**
 * Platform Module Routes - SuperAdmin only
 *
 * All routes in this module require SuperAdmin role.
 * Guard is applied at parent level for all child routes.
 */
export const platformRoutes: Routes = [
  {
    path: '',
    canActivate: [superAdminGuard],
    children: [
      {
        path: 'dashboard',
        loadComponent: () => import('./dashboard/dashboard').then((m) => m.Dashboard),
        title: 'Platform Dashboard',
      },
      {
        path: 'tenants',
        loadComponent: () => import('./tenants/tenants').then((m) => m.Tenants),
        title: 'Tenant Yönetimi',
      },
      {
        path: 'shortcode-utility',
        loadComponent: () =>
          import('./shortcode-utility/shortcode-utility').then((m) => m.ShortCodeUtility),
        title: 'ShortCode Utility',
      },
      {
        path: 'cache',
        loadComponent: () =>
          import('./cache-management/cache-management').then((m) => m.CacheManagement),
        title: 'Önbellek Yönetimi',
      },
      // Default redirect to dashboard
      { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
    ],
  },
];
