import {
  HttpErrorResponse,
  HttpEvent,
  HttpHandlerFn,
  HttpInterceptorFn,
  HttpRequest,
  HttpStatusCode,
} from '@angular/common/http';
import { inject } from '@angular/core';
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
        // Cookie expired or SecurityStamp changed — logout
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
 * Checks if the URL targets an unauthenticated identity endpoint (login, register, etc.).
 * These endpoints return 401 for bad credentials — that is NOT a session expiry and must
 * not trigger logout. The error must propagate to callers (e.g. the login form).
 *
 * Uses URL constructor + try/catch to handle both absolute and relative URLs safely.
 */
function isIdentityEndpoint(url: string): boolean {
  try {
    const path = new URL(url, location.origin).pathname;
    return path.startsWith('/api/Users/identity/');
  } catch {
    return false;
  }
}
