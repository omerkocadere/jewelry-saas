import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { SessionStore } from '@core/state';

/**
 * canMatch guard — keeps a route to a tenant's own people, mirroring `AnyTenantRolePolicy` on its
 * endpoints. A platform admin passes the module gate, having no plan to check, but has no tenant either:
 * every call on such a screen answers 403, so they go to their own start screen instead. Impersonating,
 * the session holds the tenant user's role, and they pass.
 */
export const tenantRoleGuard: CanMatchFn = () => {
  const session = inject(SessionStore);
  return session.hasTenantRole() ? true : inject(Router).parseUrl(session.landingPath());
};
