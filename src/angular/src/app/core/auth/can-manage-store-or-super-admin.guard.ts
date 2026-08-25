import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { SessionStore } from '@core/state';

/**
 * canMatch guard — mirrors the backend's `CanManageStoreOrSuperAdmin` policy exactly: TenantAdmin,
 * StockOfficer, or SuperAdmin.
 *
 * Used at the `/ai-studio` loadChildren boundary, where the two audiences want different children:
 * a tenant renders, a SuperAdmin only browses the library to curate it. The parent widens to admit
 * both and each child narrows itself, so the create page keeps `canManageStoreGuard` and stays
 * unreachable for a SuperAdmin — whose flow it would break anyway (no credits, no tenant settings,
 * no products).
 *
 * Authentication is guaranteed upstream by authGuard on the shell route; this only checks the role.
 */
export const canManageStoreOrSuperAdminGuard: CanMatchFn = () => {
  const session = inject(SessionStore);
  const router = inject(Router);

  return session.canManageStore() || session.isSuperAdmin()
    ? true
    : router.createUrlTree(['/home']);
};
