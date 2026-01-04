import { Injectable, inject } from '@angular/core';
import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { Router } from '@angular/router';
import { MessageHelper } from '../services';
import { DialogStore, ErrorStore } from '../ui';
import { SessionStore } from '../state';
import { ProblemDetails } from '../api/api-client';

@Injectable({ providedIn: 'root' })
export class ApiErrorHandlerService {
  private readonly msg = inject(MessageHelper);
  private readonly dialog = inject(DialogStore);
  private readonly errorStore = inject(ErrorStore);
  private readonly session = inject(SessionStore);
  private readonly router = inject(Router);

  // Config for auth paths (can be taken from environment if needed)
  private readonly AUTH_PATHS = ['/identity', '/register'] as const;

  public handle(
    error: HttpErrorResponse,
    parsedBody: Partial<ProblemDetails>,
    url: string,
    suppressToast: boolean
  ): void {
    const isAccountRequest = this.AUTH_PATHS.some((path) => url.includes(path));
    const title = parsedBody.title || 'Error';
    const detail = parsedBody.detail || error.message;

    // Helper for showing toast
    const showToast = (t: string, d: string) => {
      if (!isAccountRequest && !suppressToast) {
        this.msg.error(d, t);
      }
    };

    switch (error.status) {
      case HttpStatusCode.BadRequest: // 400
        this.errorStore.setFromParsed(parsedBody);
        showToast('Validation Error', this.errorStore.formattedErrorList());
        break;

      case HttpStatusCode.Unauthorized: // 401
        this.session.clearSession();
        this.router.navigate(['/login']);
        break;

      case HttpStatusCode.Forbidden: // 403
        showToast('Access Denied', 'You do not have permission to perform this action.');
        break;

      case HttpStatusCode.Conflict: // 409
        showToast(title, detail);
        break;

      case HttpStatusCode.InternalServerError: // 500
        this.dialog.show(title, detail, 'error');
        break;

      case HttpStatusCode.ServiceUnavailable: // 503
        // Specific logic or ignore
        break;

      default:
        this.handleUnknownError(error, title);
        break;
    }
  }

  private handleUnknownError(error: HttpErrorResponse, defaultTitle: string): void {
    const isNetworkError = error.status === 0;
    const title = isNetworkError ? 'Network Error' : defaultTitle;
    const msg = isNetworkError ? 'Cannot reach the server.' : error.message;
    this.dialog.show(title, msg, 'error');
  }
}
