import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { SessionStore } from '@core/state';

/**
 * canMatch guard — runs BEFORE the route is matched.
 * Unauthenticated users are redirected to login with returnUrl.
 * Returning a UrlTree aborts navigation (no fallthrough to next route).
 * Lazy-loaded child bundles are never downloaded for unauthenticated users.
 */
export const authGuard: CanMatchFn = (_route, segments) => {
  const session = inject(SessionStore);
  const router = inject(Router);

  if (session.isAuthenticated()) {
    return true;
  }

  // Reconstruct the attempted path from segments (query params intentionally omitted).
  const returnUrl = segments.length > 0 ? '/' + segments.map((s) => s.path).join('/') : undefined;
  return router.createUrlTree(['/login'], returnUrl ? { queryParams: { returnUrl } } : {});
};
