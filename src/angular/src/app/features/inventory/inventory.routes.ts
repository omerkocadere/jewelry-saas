import type { Routes } from '@angular/router';
import { recordIdParam } from '@shared/routing/record-id';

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
    canMatch: [recordIdParam('scanId')],
    loadComponent: () => import('./qr-scan/qr-scan').then((m) => m.QrScan),
    title: 'inventoryQrScan',
  },
  {
    path: ':id',
    canMatch: [recordIdParam()],
    loadComponent: () =>
      import('./inventory-scan-report/inventory-scan-report').then((m) => m.InventoryScanReport),
    title: 'inventoryReport',
  },
];
