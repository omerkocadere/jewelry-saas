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
        title: 'platformDashboard',
      },
      {
        path: 'tenants',
        loadComponent: () => import('./tenants/tenants').then((m) => m.Tenants),
        title: 'tenants',
      },
      {
        path: 'shortcode-utility',
        loadComponent: () =>
          import('./shortcode-utility/shortcode-utility').then((m) => m.ShortCodeUtility),
        title: 'shortcodeUtility',
      },
      {
        path: 'cache',
        loadComponent: () =>
          import('./cache-management/cache-management').then((m) => m.CacheManagement),
        title: 'cacheManagement',
      },
      {
        path: 'users',
        loadComponent: () =>
          import('./users/platform-user-management').then((m) => m.PlatformUserManagement),
        title: 'platformUsers',
      },
      // Default redirect to dashboard
      { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
    ],
  },
];
