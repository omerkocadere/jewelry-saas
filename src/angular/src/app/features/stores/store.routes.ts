import { Routes } from '@angular/router';

export const storeRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./store-list/store-list').then((m) => m.StoreList),
    title: 'Mağazalar',
  },
];
