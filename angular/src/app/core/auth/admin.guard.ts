import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { SessionStore } from './session.store';

/**
 * Guard to protect admin-only routes.
 * Ensures the user is authenticated and has the 'Admin' role.
 *
 * Role names should match backend IdentityRole names (case-sensitive).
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

  // 2. Check for Admin privileges using shorthand method
  if (session.isAdmin()) {
    return true;
  }

  // 3. Redirect unauthorized users to home/dashboard
  router.navigate(['/']);
  return false;
};
