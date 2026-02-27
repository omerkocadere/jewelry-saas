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
      if (error.status === HttpStatusCode.Unauthorized && !authService.isInitializing()) {
        // Cookie expired or SecurityStamp changed — logout
        authService.logout();
        return EMPTY;
      }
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
