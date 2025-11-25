import { HttpInterceptorFn } from '@angular/common/http';

/**
 * Credentials Interceptor (formerly JWT Interceptor)
 *
 * With cookie-based authentication, we don't need to manually add Authorization headers.
 * Instead, we need to ensure cookies are included in cross-origin requests.
 *
 * This interceptor sets `withCredentials: true` on all HTTP requests, which tells the browser to:
 * 1. Include cookies in requests to the API (even cross-origin)
 * 2. Save cookies from API responses
 *
 * Without this, the browser won't send/receive our HttpOnly auth cookies.
 *
 * Note: This only works because CORS is configured with AllowCredentials on the backend.
 */
export const credentialsInterceptor: HttpInterceptorFn = (req, next) => {
  // Clone the request to add withCredentials flag
  // This enables cookies to be sent/received in cross-origin requests
  const credentialsReq = req.clone({
    withCredentials: true,
  });

  return next(credentialsReq);
};
