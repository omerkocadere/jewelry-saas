import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { SessionStore } from '@core/state';

/**
 * canMatch guard — protects routes requiring store management access (TenantAdmin, StockOfficer).
 * Applied at the loadChildren boundary so the lazy bundle is never downloaded for unauthorized users.
 *
 * Authentication is guaranteed upstream by authGuard on the shell route;
 * this guard only needs to verify the role.
 */
export const canEditProductsGuard: CanMatchFn = () => {
  const session = inject(SessionStore);
  const router = inject(Router);

  return session.canManageStore() ? true : router.createUrlTree(['/home']);
};
