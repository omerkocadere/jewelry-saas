import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { inject, Service } from '@angular/core';
import { Router } from '@angular/router';
import { ProblemDetails } from '@core/api/api-client';
import { ErrorCodes, isCredentialEndpoint } from '@core/constants';
import { injectT } from '@core/i18n';
import { ErrorStore } from '@core/state';
import { GlobalDialogHelper, ToastHelper } from '@core/ui';
import { AlertSeverity } from '@shared/types';

@Service()
export class ApiErrorHandler {
  private readonly msg = inject(ToastHelper);
  private readonly dialog = inject(GlobalDialogHelper);
  private readonly errorStore = inject(ErrorStore);
  private readonly router = inject(Router);
  readonly #t = injectT();

  /**
   * NOTE: 401 redirect is NOT handled here — auth.interceptor owns that entirely
   * via authService.logout(). This service only suppresses toasts for credential flows.
   */
  public handle(
    error: HttpErrorResponse,
    parsedBody: Partial<ProblemDetails>,
    url: string,
    suppressToast: boolean,
  ): void {
    const isAccountRequest = isCredentialEndpoint(url);
    const title = parsedBody.title;
    const detail = parsedBody.detail ?? '';

    // The two ways of staying quiet are not the same strength, and it matters here:
    //
    // `suppressToast` is the caller explicitly claiming the failure, so it silences the modal
    // branches (500/503/unknown) as well. The startup session probe sets it — with the backend down,
    // its status-0 failure would otherwise open a blocking "Network error" dialog over the login
    // screen, which is exactly the interruption the flag exists to prevent.
    //
    // `isAccountRequest` is only a URL heuristic: the login form handles *credential* errors itself,
    // but it has nothing to say about a 500 from the login endpoint. That still deserves a dialog,
    // so it suppresses toasts only.
    const showToast = (d: string, t: string) => {
      if (!isAccountRequest && !suppressToast) {
        this.msg.error(d, t);
      }
    };

    const showDialog = (t: string, d: string, severity?: AlertSeverity) => {
      if (suppressToast) return;
      if (severity) this.dialog.show(t, d, severity);
      else this.dialog.showError(t, d);
    };

    switch (error.status) {
      case HttpStatusCode.BadRequest: // 400
        this.errorStore.setFromParsed(parsedBody);
        showToast(this.errorStore.formattedErrorList(), this.#t('errors.validationTitle'));
        break;

      case HttpStatusCode.Unauthorized: // 401
        // auth.interceptor is the sole owner of 401 → logout → redirect.
        // It runs AFTER this interceptor in the response chain and calls
        // authService.logout() which does the full: clearSession + navigate(['/login'])
        // + apiClient.logout() + cross-tab broadcast.
        // Doing anything here would be a double-action with an incomplete logout.
        break;

      case HttpStatusCode.PaymentRequired: // 402
        // Subscription inactive — redirect only; the banner carries the message, and
        // SubscriptionAlert is the single source of truth for its wording and severity.
        // Reaches every role, which is why /payment has no role guard and handles roles itself.
        // `void`: a cancelled navigation is nothing this handler can act on, and an unhandled
        // rejection out of an interceptor is worse than none.
        void this.router.navigate(['/payment']);
        break;

      case HttpStatusCode.Forbidden: // 403
        // Check if it's a subscription-related error
        if (parsedBody['code'] === ErrorCodes.SUBSCRIPTION_SUSPENDED_WRITE_ATTEMPT) {
          // Suspended user tried to write (POST/PUT/DELETE)
          // DON'T redirect - user can still view data (GET requests allowed)
          // Show toast message explaining write operations are disabled
          showToast(this.#t('errors.suspendedWrite'), this.#t('errors.restrictedAccess'));
        } else {
          // Generic 403 - access denied (not subscription-related)
          showToast(detail || this.#t('errors.forbidden'), this.#t('errors.accessDenied'));
        }
        break;

      case HttpStatusCode.NotFound: // 404
        showToast(detail, this.#t('errors.notFound'));
        break;

      case HttpStatusCode.Conflict: // 409
        showToast(detail, this.#t('errors.conflict'));
        break;

      case HttpStatusCode.InternalServerError: // 500
        showDialog(this.#t('errors.internalError'), detail);
        break;

      case HttpStatusCode.ServiceUnavailable: // 503
        showDialog(
          this.#t('errors.serviceUnavailable'),
          detail || this.#t('errors.serviceUnavailableDetail'),
          'warn',
        );
        break;

      default:
        this.handleUnknownError(error, title ?? undefined, detail, showDialog);
        break;
    }
  }

  private handleUnknownError(
    error: HttpErrorResponse,
    defaultTitle: string | undefined,
    detail: string,
    showDialog: (title: string, detail: string) => void,
  ): void {
    const isNetworkError = error.status === 0;
    const title = isNetworkError
      ? this.#t('errors.networkError')
      : (defaultTitle ?? this.#t('errors.error'));
    const effectiveDetail =
      detail.trim() || error.message.trim() || this.#t('errors.unexpectedError');
    const msg = isNetworkError ? this.#t('errors.networkDetail') : effectiveDetail;
    showDialog(title, msg);
  }
}
