import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { SessionStore } from './session.store';

/**
 * Guard to protect admin-only routes.
 * Ensures the user is authenticated and has the 'ADMIN' role.
 */
export const adminGuard: CanActivateFn = (route, state) => {
  const session = inject(SessionStore);
  const router = inject(Router);

  // 1. Check if user is authenticated
  if (!session.isAuthenticated()) {
    router.navigate(['/auth/login'], {
      queryParams: { returnUrl: state.url },
    });
    return false;
  }

  // 2. Check for Admin privileges
  // We use the helper method from SessionStore
  if (session.hasRole('ADMIN')) {
    return true;
  }

  // 3. Redirect unauthorized users (e.g., standard workers)
  router.navigate(['/assignment']);
  return false;
};
