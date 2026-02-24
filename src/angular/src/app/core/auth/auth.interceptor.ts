import {
  HttpErrorResponse,
  HttpEvent,
  HttpHandlerFn,
  HttpInterceptorFn,
  HttpRequest,
} from '@angular/common/http';
import { inject } from '@angular/core';
import { environment } from '@environments/environment';
import { EMPTY, Observable, catchError, filter, switchMap, take } from 'rxjs';
import { AuthService } from './auth.service';

/**
 * Auth endpoints that don't require authorization header.
 */
const SKIP_AUTH_ENDPOINTS = ['/login', '/register', '/refresh'] as const;

/**
 * Authentication Interceptor
 *
 * Responsibilities:
 * 1. Adds Authorization: Bearer <token> header to API requests
 * 2. Handles 401 responses by attempting token refresh
 * 3. Queues requests while refresh is in progress
 * 4. Calls logout() if refresh fails (redirects to login)
 *
 * Skips:
 * - Login/register/refresh endpoints (they don't need auth)
 * - Non-API requests (external URLs)
 */
export const authInterceptor: HttpInterceptorFn = (
  req: HttpRequest<unknown>,
  next: HttpHandlerFn,
): Observable<HttpEvent<unknown>> => {
  const authService = inject(AuthService);

  // Only intercept requests to our API
  if (!isApiRequest(req.url)) {
    return next(req);
  }

  // Skip auth for login, register, and refresh endpoints
  if (isAuthEndpoint(req.url)) {
    return next(req);
  }

  // Add token if available
  const token = authService.getAccessToken();
  const authReq = token ? addTokenToRequest(req, token) : req;

  return next(authReq).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401) {
        return handle401Error(req, next, authService);
      }
      throw error;
    }),
  );
};

/**
 * Check if the URL is an API request (matches environment.apiUrl)
 * Security: Only our API domain to prevent sending tokens to external URLs
 * Supports both production and local development URLs
 */
function isApiRequest(url: string): boolean {
  const matchesApiUrl = url.startsWith(environment.apiUrl);
  const matchesLocalUrl =
    !environment.production && environment.localUrl ? url.startsWith(environment.localUrl) : false;

  return matchesApiUrl || matchesLocalUrl;
}

/**
 * Check if the URL is an auth endpoint (login, register, refresh).
 * Uses URL path segment matching to prevent false positives such as
 * "/api/products/register-items" incorrectly matching "/register".
 * Passes `location.origin` as a base so that both relative and absolute
 * URLs are handled without a TypeError.
 */
function isAuthEndpoint(url: string): boolean {
  try {
    const path = new URL(url, location.origin).pathname;
    return SKIP_AUTH_ENDPOINTS.some((endpoint) => path.endsWith(endpoint));
  } catch {
    // Malformed URL — treat as non-auth to avoid leaking tokens
    return false;
  }
}

/**
 * Clone request with Authorization header
 */
function addTokenToRequest<T>(req: HttpRequest<T>, token: string): HttpRequest<T> {
  return req.clone({
    setHeaders: {
      Authorization: `Bearer ${token}`,
    },
  });
}

/**
 * Handle 401 error by attempting token refresh.
 * Queues subsequent requests while refresh is in progress.
 *
 * Angular best practice: Centralized error recovery with proper cleanup
 */
function handle401Error(
  req: HttpRequest<unknown>,
  next: HttpHandlerFn,
  authService: AuthService,
): Observable<HttpEvent<unknown>> {
  if (!authService.isRefreshing) {
    authService.isRefreshing = true;
    authService.refreshTokenSubject.next(null);

    // No refresh token available - logout silently
    if (!authService.hasRefreshToken()) {
      authService.isRefreshing = false;
      authService.logout();
      return EMPTY;
    }

    // Attempt to refresh the token
    return authService.refreshToken().pipe(
      switchMap((response) => {
        authService.isRefreshing = false;

        if (response?.accessToken) {
          authService.refreshTokenSubject.next(response.accessToken);
          return next(addTokenToRequest(req, response.accessToken));
        }

        // No valid token received, logout
        authService.logout();
        return EMPTY;
      }),
      catchError(() => {
        // Cleanup and logout on refresh failure
        authService.isRefreshing = false;
        authService.logout();
        return EMPTY;
      }),
    );
  }

  // Already refreshing - wait for new token then retry
  return authService.refreshTokenSubject.pipe(
    filter((token): token is string => token !== null),
    take(1),
    switchMap((token) => next(addTokenToRequest(req, token))),
  );
}
