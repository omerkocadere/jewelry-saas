import type { HttpInterceptorFn } from '@angular/common/http';
import { environment } from '@environments/environment';

/**
 * The generated client asks for `/api/...`, which is already right in production — the Angular build
 * is served from the backend's own wwwroot. Only development needs the origin prepended. Scoped to
 * `/api/` so Transloco's `assets/i18n/*.json` is left alone.
 *
 * The branch is taken once at load, not per request: with an empty `apiUrl` the other form would
 * clone every API request only to hand back an identical one.
 */
export const apiBaseUrlInterceptor: HttpInterceptorFn = environment.apiUrl
  ? (req, next) =>
      next(req.url.startsWith('/api/') ? req.clone({ url: environment.apiUrl + req.url }) : req)
  : (req, next) => next(req);
