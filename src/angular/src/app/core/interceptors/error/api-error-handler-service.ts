import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Router } from '@angular/router';
import { ProblemDetails } from '@core/api/api-client';
import { ErrorCodes } from '@core/constants';
import { ToastHelper } from '@core/services';
import { SessionStore } from '@core/state';
import { GlobalDialogHelper, ErrorStore } from '@core/ui';

@Injectable({ providedIn: 'root' })
export class ApiErrorHandlerService {
  private readonly msg = inject(ToastHelper);
  private readonly dialog = inject(GlobalDialogHelper);
  private readonly errorStore = inject(ErrorStore);
  private readonly session = inject(SessionStore);
  private readonly router = inject(Router);

  // Config for auth paths (can be taken from environment if needed)
  private readonly AUTH_PATHS = ['/identity', '/register'] as const;

  public handle(
    error: HttpErrorResponse,
    parsedBody: Partial<ProblemDetails>,
    url: string,
    suppressToast: boolean,
  ): void {
    const isAccountRequest = this.AUTH_PATHS.some((path) => url.includes(path));
    const title = parsedBody.title || 'Error';
    const detail = parsedBody.detail || error.message;

    // Helper for showing toast
    const showToast = (d: string, t: string) => {
      if (!isAccountRequest && !suppressToast) {
        this.msg.error(d, t);
      }
    };

    switch (error.status) {
      case HttpStatusCode.BadRequest: // 400
        this.errorStore.setFromParsed(parsedBody);
        showToast(this.errorStore.formattedErrorList(), 'Validation Error');
        break;

      case HttpStatusCode.Unauthorized: // 401
        this.session.clearSession();
        this.router.navigate(['/login']);
        break;

      case HttpStatusCode.PaymentRequired: // 402
        // Subscription inactive - redirect only (banner shows message)
        // Single source of truth: SubscriptionStore generates all subscription messages
        this.router.navigate(['/payment']);
        break;

      case HttpStatusCode.Forbidden: // 403
        // Check if it's a subscription-related error
        if (title === ErrorCodes.SUBSCRIPTION_SUSPENDED_WRITE_ATTEMPT) {
          // Suspended user tried to write (POST/PUT/DELETE)
          // DON'T redirect - user can still view data (GET requests allowed)
          // Show toast message explaining write operations are disabled
          showToast(
            'Aboneliğiniz askıda olduğu için sadece görüntüleme yapabilirsiniz. Düzenleme, ekleme ve silme işlemleri için lütfen ödeme yapın.',
            'Kısıtlı Erişim',
          );
        } else {
          // Generic 403 - access denied (not subscription-related)
          showToast('Bu işlem için yetkiniz yok.', title);
        }
        break;

      case HttpStatusCode.NotFound: // 404
        showToast(detail, title);
        break;

      case HttpStatusCode.Conflict: // 409
        showToast(detail, title);
        break;

      case HttpStatusCode.InternalServerError: // 500
        this.dialog.show(title, detail, 'error');
        break;

      case HttpStatusCode.ServiceUnavailable: // 503
        // Specific logic or ignore
        break;

      default:
        this.handleUnknownError(error, title, detail);
        break;
    }
  }

  private handleUnknownError(error: HttpErrorResponse, defaultTitle: string, detail: string): void {
    const isNetworkError = error.status === 0;
    const title = isNetworkError ? 'Network Error' : defaultTitle;
    const effectiveDetail =
      (detail && detail.trim().length > 0 ? detail : '') ||
      (error.message && error.message.trim().length > 0 ? error.message : '') ||
      'An unexpected error occurred.';
    const msg = isNetworkError ? 'Cannot reach the server.' : effectiveDetail;
    this.dialog.show(title, msg, 'error');
  }
}
