import type { Routes } from '@angular/router';

export const complianceRoutes: Routes = [
  {
    path: '',
    title: 'compliance',
    loadComponent: () => import('./review-list/review-list').then((m) => m.ReviewList),
  },
  {
    path: ':id',
    title: 'complianceReview',
    loadComponent: () => import('./review-detail/review-detail').then((m) => m.ReviewDetail),
  },
];
