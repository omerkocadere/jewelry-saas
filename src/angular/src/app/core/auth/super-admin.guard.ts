import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { SessionStore } from './session.store';

/**
 * Guard to protect SuperAdmin-only routes.
 * Ensures the user is authenticated and has the 'SuperAdmin' role.
 *
 * Role names should match backend IdentityRole names (case-sensitive).
 */
export const superAdminGuard: CanActivateFn = (route, state) => {
  const session = inject(SessionStore);
  const router = inject(Router);

  // 1. Check if user is authenticated
  if (!session.isAuthenticated()) {
    router.navigate(['/login'], {
      queryParams: { returnUrl: state.url },
    });
    return false;
  }

  // 2. Check for SuperAdmin privileges
  if (session.isSuperAdmin()) {
    return true;
  }

  // 3. Redirect unauthorized users to home/dashboard
  router.navigate(['/']);
  return false;
};
