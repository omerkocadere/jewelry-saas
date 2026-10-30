import { inject, Service } from '@angular/core';
import { PreloadingStrategy, Route } from '@angular/router';
import { Observable, of } from 'rxjs';
import { SessionStore } from '@core/state';

/**
 * Preloads every lazy route, but only once there is a session.
 *
 * `PreloadAllModules` was here before and does not consult guards: the router's preloader only skips
 * a route carrying the deprecated `canLoad`, and only on the `loadChildren` branch
 * (`RouterPreloader.processRoutes`). Every route in this app is `loadComponent` + `canMatch`, which
 * that check never reaches — so the shell was preloaded regardless of `authGuard`, and the preloader
 * then recursed into its children and pulled the whole authenticated app down with it. Measured on an
 * anonymous login page: 80 chunks, 2.99 MB, none of it reachable without signing in.
 *
 * Gating on the session keeps what preloading was for — a logged-in user still finds every screen in
 * cache before they click it — and drops it for visitors who can never navigate there: the login and
 * register pages, the public landing page, and the QR-code product pages a customer opens in a tenant.
 *
 * The strategy is re-consulted on every `NavigationEnd`, so signing in is itself the trigger: the
 * navigation to /home that follows a successful login is when preloading starts.
 */
@Service()
export class PreloadWhenAuthenticated implements PreloadingStrategy {
  private readonly session = inject(SessionStore);

  preload(_route: Route, load: () => Observable<unknown>): Observable<unknown> {
    return this.session.isAuthenticated() ? load() : of(null);
  }
}
