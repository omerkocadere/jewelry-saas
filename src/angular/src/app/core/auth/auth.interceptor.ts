import {
  HttpErrorResponse,
  HttpEvent,
  HttpHandlerFn,
  HttpInterceptorFn,
  HttpRequest,
  HttpStatusCode,
} from '@angular/common/http';
import { inject } from '@angular/core';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/services';
import { environment } from '@environments/environment';
import { EMPTY, Observable, catchError, throwError } from 'rxjs';
import { AuthService } from './auth.service';

/**
 * Authentication Interceptor — Cookie-based, simplified
 *
 * In cookie auth, the only responsibility: logout on 401 response.
 */
export const authInterceptor: HttpInterceptorFn = (
  req: HttpRequest<unknown>,
  next: HttpHandlerFn,
): Observable<HttpEvent<unknown>> => {
  const authService = inject(AuthService);
  const toast = inject(ToastHelper);
  const t = injectT();

  if (!isApiRequest(req.url)) {
    return next(req);
  }

  return next(req).pipe(
    catchError((error: HttpErrorResponse) => {
      if (
        error.status === HttpStatusCode.Unauthorized &&
        !authService.isInitializing() &&
        !authService.isLoggingOut() &&
        !isIdentityEndpoint(req.url)
      ) {
        // If the backend set X-Session-Takeover, show a contextual message before logout.
        // This header is set by SessionVersionStampValidator when a newer login was detected
        // (SessionVersion mismatch), which is a different UX from an ordinary session expiry.
        if (error.headers.get('X-Session-Takeover') === 'true') {
          toast.warn(t('auth.sessionTakenOver'));
        }

        authService.logout();
        return EMPTY;
      }
      // For identity endpoints (login, register, etc.), propagate the error so callers
      // (e.g. the login form) can handle 401 as "invalid credentials" themselves.
      return throwError(() => error);
    }),
  );
};

/**
 * Checks if the given URL belongs to our own API.
 * Security: Interceptor only runs for our own API domain.
 * Supports both production and local development URLs.
 */
function isApiRequest(url: string): boolean {
  const matchesApiUrl = url.startsWith(environment.apiUrl);
  const matchesLocalUrl =
    !environment.production && environment.localUrl ? url.startsWith(environment.localUrl) : false;

  return matchesApiUrl || matchesLocalUrl;
}

/**
 * Checks if the URL targets an unauthenticated auth endpoint (login, register, etc.).
 * These endpoints return 4xx for bad credentials — that is NOT a session expiry and must
 * not trigger logout. The error must propagate to callers (e.g. the login form).
 *
 * Uses URL constructor + try/catch to handle both absolute and relative URLs safely.
 */
function isIdentityEndpoint(url: string): boolean {
  try {
    const path = new URL(url, location.origin).pathname;
    return (
      path.startsWith('/api/Users/identity/') ||
      // Custom login endpoint — wrong credentials return 4xx and must not trigger logout.
      path === '/api/Users/login'
    );
  } catch {
    return false;
  }
}
