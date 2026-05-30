import { Routes } from '@angular/router';

export const inventoryRoutes: Routes = [
  {
    path: '',
    loadComponent: () =>
      import('./inventory-scan-list/inventory-scan-list').then((m) => m.InventoryScanList),
    title: 'inventory',
  },
  {
    path: 'qr-scan-start',
    loadComponent: () => import('./qr-scan-start/qr-scan-start').then((m) => m.QrScanStart),
    title: 'inventoryQrScanStart',
  },
  {
    path: 'qr-scan/:scanId',
    loadComponent: () => import('./qr-scan/qr-scan').then((m) => m.QrScan),
    title: 'inventoryQrScan',
  },
  {
    path: ':id',
    loadComponent: () =>
      import('./inventory-scan-report/inventory-scan-report').then((m) => m.InventoryScanReport),
    title: 'inventoryReport',
  },
];
