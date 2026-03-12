import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { SessionStore } from '@core/state';

/**
 * canMatch guard — protects TenantAdmin routes.
 * Applied at the loadChildren boundary in app.routes.ts so the lazy bundle
 * is never downloaded for users without the TenantAdmin role.
 *
 * Authentication is guaranteed upstream by authGuard on the shell route;
 * this guard only needs to verify the role.
 */
export const adminGuard: CanMatchFn = () => {
  const session = inject(SessionStore);
  const router = inject(Router);

  return session.isTenantAdmin() ? true : router.createUrlTree(['/home']);
};
