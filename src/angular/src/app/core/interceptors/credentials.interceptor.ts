import type { HttpInterceptorFn } from '@angular/common/http';

/**
 * Credentials Interceptor
 *
 * Cookie-based auth requires `withCredentials: true` on all requests so the browser:
 * 1. Includes HttpOnly auth cookies in cross-origin requests to the API
 * 2. Saves Set-Cookie headers from API responses
 *
 * Requires: CORS `AllowCredentials()` + explicit origins on backend.
 */
export const credentialsInterceptor: HttpInterceptorFn = (req, next) =>
  next(req.clone({ withCredentials: true }));
