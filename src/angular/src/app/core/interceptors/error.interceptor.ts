// error.interceptor.ts
import {
  HttpContextToken,
  HttpErrorResponse,
  HttpInterceptorFn,
  HttpResponse,
} from '@angular/common/http';
import { inject, isDevMode } from '@angular/core';
import { from, throwError } from 'rxjs';
import { catchError, finalize, mergeMap, tap } from 'rxjs/operators';

import { ApiErrorHandlerService } from './api-error-handler-service';
import { DevLogger, generateRequestId, parseErrorBody } from './http-utils';

// Context Token
export const SUPPRESS_ERROR_TOAST = new HttpContextToken<boolean>(() => false);

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  // Dependencies
  const errorHandler = inject(ApiErrorHandlerService);

  // Setup Request State
  const startTime = Date.now();
  const requestId = generateRequestId();
  const isDev = isDevMode();
  const suppressToast = req.context.get(SUPPRESS_ERROR_TOAST);

  if (isDev) {
    DevLogger.logRequest(req, requestId);
  }

  return next(req).pipe(
    tap((event) => {
      if (isDev && event instanceof HttpResponse) {
        DevLogger.logResponse(requestId, Date.now() - startTime, event);
      }
    }),
    catchError((error: HttpErrorResponse) => {
      // Async parsing should not break the RxJS stream
      return from(parseErrorBody(error)).pipe(
        mergeMap((parsedBody) => {
          if (isDev) {
            // Logging after Blob is parsed is more meaningful
            console.error(`❌ [${requestId}] Error Parsed:`, parsedBody);
          }

          // Business Logic Delegation
          errorHandler.handle(error, parsedBody, req.url, suppressToast);

          // Rethrow the error (so components can also be notified)
          return throwError(() => error);
        })
      );
    }),
    finalize(() => {
      if (isDev) {
        console.debug(`🏁 [${requestId}] Completed in ${Date.now() - startTime}ms`);
      }
    })
  );
};
