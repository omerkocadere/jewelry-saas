import { Routes } from '@angular/router';
import { authGuard } from '@core/auth';

/**
 * Subscription Routes
 *
 * These routes are always accessible, even for Inactive subscriptions.
 * The payment page is whitelisted in SubscriptionStatusMiddleware.
 */
export const subscriptionRoutes: Routes = [
  {
    path: '',
    canActivate: [authGuard],
    children: [
      {
        path: 'payment',
        loadComponent: () => import('./payment/payment').then((m) => m.SubscriptionPayment),
        title: 'Abonelik Ödemesi',
      },
    ],
  },
];
