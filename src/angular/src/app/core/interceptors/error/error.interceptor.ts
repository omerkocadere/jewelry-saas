import { HttpErrorResponse, HttpInterceptorFn, HttpResponse } from '@angular/common/http';
import { inject, isDevMode } from '@angular/core';
import { from, throwError } from 'rxjs';
import { catchError, finalize, mergeMap, tap } from 'rxjs/operators';
import { SUPPRESS_ERRORS } from '../http-context';
import { ApiErrorHandler } from './api-error-handler';
import { DevLogger, generateRequestId, parseErrorBody } from './http-utils';

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  // Dependencies
  const errorHandler = inject(ApiErrorHandler);

  // Setup Request State
  const startTime = Date.now();
  const requestId = generateRequestId();
  const isDev = isDevMode();
  const suppression = req.context.get(SUPPRESS_ERRORS);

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
            // Logging after the Blob is parsed is more meaningful.
            if (suppression === 'all') DevLogger.logHandled(requestId, parsedBody);
            else DevLogger.logError(requestId, parsedBody);
          }

          // Business Logic Delegation
          errorHandler.handle(error, parsedBody, req.url, suppression);

          // Rethrow the error (so components can also be notified)
          return throwError(() => error);
        }),
      );
    }),
    finalize(() => {
      if (isDev) {
        DevLogger.logCompleted(requestId, Date.now() - startTime);
      }
    }),
  );
};
