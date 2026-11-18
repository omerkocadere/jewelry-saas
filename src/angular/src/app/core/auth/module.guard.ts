import { inject } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import type { TenantModule } from '@core/constants';
import { SessionStore } from '@core/state';

/**
 * canMatch guard — keeps a route to the plans that include its module, mirroring the module gate on
 * the route's endpoint group. A session the plan leaves out goes to its own start screen rather than
 * `/home`, which a tenant that bought only the online orders cannot open either: sending it there
 * would bounce it twice.
 *
 * Cannot loop: `landingPath` only ever names a screen this guard lets the same session into, or
 * `/profile`, which carries no module.
 */
export const moduleGuard =
  (module: TenantModule): CanMatchFn =>
  () => {
    const session = inject(SessionStore);
    return session.canUseModule(module) ? true : inject(Router).parseUrl(session.landingPath());
  };
