import { Routes } from '@angular/router';

export const inventoryRoutes: Routes = [
  {
    path: '',
    loadComponent: () =>
      import('./inventory-scan-list/inventory-scan-list').then((m) => m.InventoryScanList),
    title: 'inventory',
  },
  {
    path: ':id',
    loadComponent: () =>
      import('./inventory-scan-report/inventory-scan-report').then((m) => m.InventoryScanReport),
    title: 'inventoryReport',
  },
];
