import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { SessionStore } from './session.store';

export const authGuard: CanActivateFn = (route, state) => {
  const session = inject(SessionStore);
  const router = inject(Router);

  // Check the computed signal from SessionStore
  if (session.isAuthenticated()) {
    return true;
  }

  // User is not authenticated, redirect to login page
  // We pass the attempted URL as a query param to redirect back after login
  router.navigate(['/auth/login'], {
    queryParams: { returnUrl: state.url },
  });

  return false;
};
