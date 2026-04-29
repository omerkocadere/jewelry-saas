import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { SessionStore } from '@core/state';

/**
 * canMatch guard — protects routes accessible by TenantAdmin or SuperAdmin.
 * Applied at the loadChildren boundary so the lazy bundle is never downloaded
 * for users with only the TenantStaff role.
 *
 * Authentication is guaranteed upstream by authGuard on the shell route;
 * this guard only needs to verify the role.
 */
export const tenantAdminOrSuperAdminGuard: CanMatchFn = () => {
  const session = inject(SessionStore);
  const router = inject(Router);

  return session.isAnyAdmin() ? true : router.createUrlTree(['/home']);
};
