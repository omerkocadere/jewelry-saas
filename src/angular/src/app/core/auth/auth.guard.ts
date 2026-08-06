import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { SessionStore } from '@core/state';

/**
 * canMatch guard — runs BEFORE the route is matched, so a navigation an anonymous user attempts
 * never downloads the bundle behind it. Returning a UrlTree aborts navigation rather than falling
 * through to the next route, and carries the attempted path back as `returnUrl`.
 *
 * It does **not** cover preloading, which bypasses navigation entirely — see
 * {@link PreloadWhenAuthenticated}, which is what stops anonymous visitors downloading this app.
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
