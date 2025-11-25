import {
  HttpContextToken,
  HttpErrorResponse,
  HttpInterceptorFn,
  HttpRequest,
  HttpResponse,
} from '@angular/common/http';
import { inject, isDevMode } from '@angular/core';
import { Router } from '@angular/router';
import { throwError } from 'rxjs';
import { catchError, finalize, tap } from 'rxjs/operators';
import { SessionStore } from '../auth';
import { MessageHelper } from '../services';
import { DialogStore, ErrorStore } from '../ui';

// Token to suppress error toast for specific requests
export const SUPPRESS_ERROR_TOAST = new HttpContextToken<boolean>(() => false);

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  // ============ INJECTIONS ============
  const msg = inject(MessageHelper);
  const dialog = inject(DialogStore); // DialogHelper -> DialogStore
  const errorStore = inject(ErrorStore); // ErrorService -> ErrorStore
  const session = inject(SessionStore); // Use SessionStore instead of AccountApi (to break the cycle)
  const router = inject(Router);

  // ============ SETUP ============
  const startTime = Date.now();
  const requestId = generateRequestId();
  const isAccountRequest = req.url.includes('/account'); // Or '/auth'
  const suppressToast = req.context.get(SUPPRESS_ERROR_TOAST);

  // When a new request starts, clear old global UI errors
  // (Note: In parallel requests, they may overwrite each other, but this is usually desired)
  errorStore.clearErrors();
  dialog.close();

  if (isDevMode()) logRequest(req, requestId);

  // ============ HANDLER ============
  return next(req).pipe(
    tap((response) => {
      if (response instanceof HttpResponse && isDevMode()) {
        logResponse(requestId, startTime, undefined, response);
      }
    }),
    catchError((error: HttpErrorResponse) => {
      if (isDevMode()) logResponse(requestId, startTime, error);

      const title = error.error?.title || 'Error';
      const detail = error.error?.detail || error.message;

      // Helper: Show toast (conditionally)
      const showToast = (t: string, d: string) => {
        if (!isAccountRequest && !suppressToast) {
          msg.error(d, t);
        }
      };

      switch (error.status) {
        // 400: Validation Errors
        case 400:
          errorStore.setFromResponse(error); // Store parses the response
          // Show validation errors as a single string in toast
          showToast('Validation Error', errorStore.formattedErrorList());
          break;

        // 401: Unauthorized (Not logged in or session expired)
        case 401: {
          if (isAccountRequest) {
            // If the user is already trying to log in and gets 401 (wrong password, etc.)
            // Just show a warning, do not logout.
            msg.error(detail, 'Login Failed');
          } else {
            // If the user gets 401 while browsing (cookie expired)
            // Clear client session and redirect to login.
            session.clearSession();
            router.navigate(['/auth/login']); // Optional: Redirect
          }
          break;
        }

        // 403: Forbidden (Unauthorized Access)
        case 403:
          showToast('Access Denied', 'You do not have permission to perform this action.');
          break;

        // 404: Not Found
        case 404:
          showToast('Not Found', 'The requested resource was not found.');
          break;

        // 409: Conflict
        case 409:
          showToast(title, detail);
          break;

        // 500: Server Error (Serious error, open dialog)
        case 500:
          dialog.show(title, detail, 'error'); // DialogStore action
          break;

        // Others (Network error etc.)
        default: {
          // If status is 0 (Server down or CORS error)
          const finalTitle = error.status === 0 ? 'Network Error' : title;
          const finalMsg = error.status === 0 ? 'Cannot reach the server.' : error.message;
          dialog.show(finalTitle, finalMsg, 'error');
          break;
        }
      }

      return throwError(() => error);
    }),
    finalize(() => {
      if (isDevMode()) {
        const duration = Date.now() - startTime;
        console.debug(`🏁 [${requestId}] Finished in ${duration}ms`);
      }
    })
  );
};

// ============ INTERNAL UTILS ============

function generateRequestId(): string {
  return Math.random().toString(36).substring(2, 8).toUpperCase();
}

function logRequest(req: HttpRequest<unknown>, requestId: string): void {
  console.groupCollapsed(`🚀 Req [${requestId}] ${req.method} ${req.url}`);
  console.log('Body:', req.body);
  console.log('Params:', req.params.toString());
  console.groupEnd();
}

function logResponse(
  requestId: string,
  startTime: number,
  error?: HttpErrorResponse,
  responseData?: unknown
) {
  const duration = Date.now() - startTime;
  if (error) {
    console.groupCollapsed(`❌ Err [${requestId}] ${error.status} (${duration}ms)`);
    console.error(error);
    console.groupEnd();
  } else {
    console.groupCollapsed(`✅ Res [${requestId}] 200 OK (${duration}ms)`);
    console.log(responseData);
    console.groupEnd();
  }
}
