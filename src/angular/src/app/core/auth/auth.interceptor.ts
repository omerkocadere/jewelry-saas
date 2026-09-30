import {
  HttpErrorResponse,
  HttpEvent,
  HttpHandlerFn,
  HttpInterceptorFn,
  HttpRequest,
  HttpStatusCode,
} from '@angular/common/http';
import { inject } from '@angular/core';
import { isCredentialEndpoint } from '@core/constants';
import { injectT } from '@core/i18n';
import { SESSIONLESS } from '@core/interceptors';
import { ToastHelper } from '@core/ui';
import { environment } from '@environments/environment';
import { safeParseUrl } from '@core/utils/url.utils';
import { EMPTY, Observable, catchError, throwError } from 'rxjs';
import { AuthManager } from './auth-manager';

// Resolved once at module load — `environment.apiUrl` is a build-time constant, so re-parsing it
// on every request `isApiRequest` handles would just repeat the same result. In production it is
// `''`, which resolves against `safeParseUrl`'s default base to the page's own origin: the backend
// serves the app, so API requests are relative.
//
// Requires a browser. `safeParseUrl` needs `location` for that default base, and without it this is
// `null` — which makes `isApiRequest` answer `false` for *every* request, silently disabling the
// 401→logout path rather than erroring. No SSR/prerender target is configured (angular.json has no
// server builder), so it cannot happen today; adding one means giving this an explicit origin first.
const apiOrigin = safeParseUrl(environment.apiUrl);

/**
 * Authentication Interceptor — Cookie-based, simplified
 *
 * In cookie auth, the only responsibility: logout on 401 response.
 */
export const authInterceptor: HttpInterceptorFn = (
  req: HttpRequest<unknown>,
  next: HttpHandlerFn,
): Observable<HttpEvent<unknown>> => {
  const auth = inject(AuthManager);
  const toast = inject(ToastHelper);
  const t = injectT();

  if (!isApiRequest(req.url)) {
    return next(req);
  }

  return next(req).pipe(
    catchError((error: HttpErrorResponse) => {
      if (
        error.status === HttpStatusCode.Unauthorized &&
        !auth.isInitializing() &&
        !auth.isLoggingOut() &&
        !isCredentialEndpoint(req.url) &&
        !req.context.get(SESSIONLESS)
      ) {
        // If the backend set X-Session-Takeover, show a contextual message before logout.
        // This header is set by SessionVersionStampValidator when a newer login was detected
        // (SessionVersion mismatch), which is a different UX from an ordinary session expiry.
        if (error.headers.get('X-Session-Takeover') === 'true') {
          toast.warn(t('auth.sessionTakenOver'));
        }

        auth.logout();
        return EMPTY;
      }
      // For credential endpoints (login, register, etc.), propagate the error so callers
      // (e.g. the login form) can handle 401 as "invalid credentials" themselves.
      return throwError(() => error);
    }),
  );
};

/**
 * Checks if the given URL belongs to our own API — the gate that keeps 401-triggered logout off
 * third-party responses.
 *
 * Compared by resolved origin + `/api/` path rather than `startsWith(apiUrl)`: in production
 * `apiUrl` is `''` (the backend serves the app from its own origin, so requests are relative), and
 * `'anything'.startsWith('')` is always true — a prefix test would classify *every* request,
 * including assets and third-party hosts, as ours. Resolving against `location.origin` handles the
 * relative and absolute forms with one rule, the same way {@link isCredentialEndpoint} does.
 */
function isApiRequest(url: string): boolean {
  const target = safeParseUrl(url);
  return (
    target !== null &&
    apiOrigin !== null &&
    target.origin === apiOrigin.origin &&
    target.pathname.startsWith('/api/')
  );
}
