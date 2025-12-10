import {
  HttpContextToken,
  HttpErrorResponse,
  HttpInterceptorFn,
  HttpRequest,
  HttpResponse,
} from '@angular/common/http';
import { inject, isDevMode } from '@angular/core';
import { Router } from '@angular/router';
import { from, throwError } from 'rxjs';
import { catchError, finalize, mergeMap, tap } from 'rxjs/operators';
import { SessionStore } from '../state';
import { ProblemDetails } from '../models';
import { MessageHelper } from '../services';
import { DialogStore, ErrorStore } from '../ui';

/**
 * Auth-related API path segments.
 * Used to suppress error toasts for auth-related requests (handled by components)
 */
const AUTH_PATHS = ['/identity', '/register'] as const;

// Token to suppress error toast for specific requests
export const SUPPRESS_ERROR_TOAST = new HttpContextToken<boolean>(() => false);

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  // ============ INJECTIONS ============
  const msg = inject(MessageHelper);
  const dialog = inject(DialogStore);
  const errorStore = inject(ErrorStore);
  const session = inject(SessionStore);
  const router = inject(Router);

  // ============ SETUP ============
  const startTime = Date.now();
  const requestId = generateRequestId();
  const isAccountRequest = AUTH_PATHS.some((path) => req.url.includes(path));
  const suppressToast = req.context.get(SUPPRESS_ERROR_TOAST);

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

      // Parse error body (may be Blob) then handle
      return from(parseErrorBody(error)).pipe(
        mergeMap((parsed: ProblemDetails) => {
          handleError(error, parsed, {
            msg,
            dialog,
            errorStore,
            session,
            router,
            isAccountRequest,
            suppressToast,
          });
          return throwError(() => error);
        })
      );
    }),
    finalize(() => {
      if (isDevMode()) {
        const duration = Date.now() - startTime;
        console.debug(`🏁 [${requestId}] Finished in ${duration}ms`);
      }
    })
  );
};

// ============ ERROR HANDLING ============

interface ErrorHandlerContext {
  msg: MessageHelper;
  dialog: DialogStore;
  errorStore: ErrorStore;
  session: SessionStore;
  router: Router;
  isAccountRequest: boolean;
  suppressToast: boolean;
}

function handleError(error: HttpErrorResponse, parsed: ProblemDetails, ctx: ErrorHandlerContext) {
  const title = parsed.title || 'Error';
  const detail = parsed.detail || error.message;

  const showToast = (t: string, d: string) => {
    if (!ctx.isAccountRequest && !ctx.suppressToast) {
      ctx.msg.error(d, t);
    }
  };

  switch (error.status) {
    case 400:
      ctx.errorStore.setFromParsed(parsed);
      showToast('Validation Error', ctx.errorStore.formattedErrorList());
      break;

    case 401:
      ctx.session.clearSession();
      ctx.router.navigate(['/login']);

      break;

    case 403:
      showToast('Access Denied', 'You do not have permission to perform this action.');
      break;

    case 404:
      // showToast('Not Found', 'The requested resource was not found.');
      break;

    case 409:
      showToast(title, detail);
      break;

    case 500:
      ctx.dialog.show(title, detail, 'error');
      break;

    case 503:
      break;

    default: {
      const finalTitle = error.status === 0 ? 'Network Error' : title;
      const finalMsg = error.status === 0 ? 'Cannot reach the server.' : error.message;
      ctx.dialog.show(finalTitle, finalMsg, 'error');
      break;
    }
  }
}

// ============ INTERNAL UTILS ============

function generateRequestId(): string {
  return Math.random().toString(36).substring(2, 8).toUpperCase();
}

async function parseBlob(blob: Blob): Promise<unknown> {
  const text = await blob.text();
  try {
    return JSON.parse(text);
  } catch {
    return text;
  }
}

async function parseErrorBody(error: HttpErrorResponse): Promise<ProblemDetails> {
  const body = error.error;
  if (body instanceof Blob) {
    const parsed = await parseBlob(body);
    return typeof parsed === 'object' && parsed !== null ? (parsed as ProblemDetails) : {};
  }
  return typeof body === 'object' && body !== null ? body : {};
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
  responseData?: HttpResponse<unknown>
) {
  const duration = Date.now() - startTime;

  const logParsed = (icon: string, status: number, data: unknown, isError: boolean) => {
    console.groupCollapsed(`${icon} [${requestId}] ${status} (${duration}ms)`);
    isError ? console.error(data) : console.log(data);
    console.groupEnd();
  };

  if (error) {
    const errorBody = error.error;
    if (errorBody instanceof Blob) {
      parseBlob(errorBody).then((parsed) => logParsed('❌ Err', error.status, parsed, true));
    } else {
      logParsed('❌ Err', error.status, errorBody ?? error.message, true);
    }
  } else if (responseData) {
    const body = responseData.body;
    if (body instanceof Blob && body.type === 'application/json') {
      parseBlob(body).then((parsed) => logParsed('✅ Res', responseData.status, parsed, false));
    } else {
      logParsed('✅ Res', responseData.status, body, false);
    }
  }
}
