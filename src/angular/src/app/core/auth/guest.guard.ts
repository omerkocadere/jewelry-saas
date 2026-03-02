import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { SessionStore } from '@core/state';

/**
 * Prevents authenticated users from accessing guest-only pages (login, register).
 * Redirects to /home if the user is already authenticated.
 *
 * Complements authGuard: authGuard keeps unauthenticated users out of the app,
 * guestGuard keeps authenticated users out of the auth pages.
 */
export const guestGuard: CanActivateFn = () => {
  const session = inject(SessionStore);
  const router = inject(Router);

  return session.isAuthenticated() ? router.createUrlTree(['/home']) : true;
};
