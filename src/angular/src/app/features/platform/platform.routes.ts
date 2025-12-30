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
    title: 'Platform Yönetimi',
    children: [
      {
        path: 'dashboard',
        loadComponent: () => import('../admin/dashboard/dashboard').then((m) => m.Dashboard),
        title: 'Platform Dashboard',
      },
      {
        path: 'tenants',
        loadComponent: () => import('../admin/tenants/tenants').then((m) => m.Tenants),
        title: 'Tenant Yönetimi',
      },
      {
        path: 'products',
        children: [
          {
            path: '',
            loadComponent: () =>
              import('../products/products-list').then((m) => m.ProductsListComponent),
            title: 'Platform Products',
          },
          {
            path: 'create',
            loadComponent: () =>
              import('../products/product-form-dialog/product-form-dialog').then(
                (m) => m.ProductFormDialog
              ),
            title: 'New Product',
          },
          {
            path: ':id/edit',
            loadComponent: () =>
              import('../products/product-form-dialog/product-form-dialog').then(
                (m) => m.ProductFormDialog
              ),
            title: 'Edit Product',
          },
        ],
      },
      // Default redirect to dashboard
      { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
    ],
  },
];
