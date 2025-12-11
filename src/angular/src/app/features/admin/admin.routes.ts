import { Routes } from '@angular/router';
import { superAdminGuard } from '@core/auth';

/**
 * Admin Module Routes - SuperAdmin only
 *
 * All routes in this module require SuperAdmin role.
 * Guard is applied at parent level for all child routes.
 */
export const adminRoutes: Routes = [
  {
    path: '',
    canActivate: [superAdminGuard],
    title: 'Admin Paneli',
    children: [
      {
        path: 'dashboard',
        loadComponent: () => import('./dashboard/dashboard').then((m) => m.Dashboard),
        title: 'Dashboard',
      },
      {
        path: 'tenants',
        loadComponent: () => import('./tenants/tenants').then((m) => m.Tenants),
        title: 'Tenant Yönetimi',
      },
      // Default redirect to dashboard
      { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
    ],
  },
];
