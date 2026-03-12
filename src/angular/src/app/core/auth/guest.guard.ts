import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { SessionStore } from '@core/state';

/**
 * canMatch guard — prevents authenticated users from accessing guest-only pages.
 * If authenticated, returns a UrlTree redirect to /home (navigation aborted).
 * If not authenticated, returns true so the route is matched normally.
 *
 * Complements authGuard: authGuard keeps unauthenticated users out of the app,
 * guestGuard keeps authenticated users out of the auth pages.
 */
export const guestGuard: CanMatchFn = () => {
  const session = inject(SessionStore);
  const router = inject(Router);

  return session.isAuthenticated() ? router.createUrlTree(['/home']) : true;
};
