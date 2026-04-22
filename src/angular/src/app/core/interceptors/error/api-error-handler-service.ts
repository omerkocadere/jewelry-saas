import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Router } from '@angular/router';
import { injectT } from '@core/i18n';
import { ProblemDetails } from '@core/api/api-client';
import { ErrorCodes } from '@core/constants';
import { ToastHelper } from '@core/services';
import { GlobalDialogHelper, ErrorStore } from '@core/ui';

@Injectable({ providedIn: 'root' })
export class ApiErrorHandlerService {
  private readonly msg = inject(ToastHelper);
  private readonly dialog = inject(GlobalDialogHelper);
  private readonly errorStore = inject(ErrorStore);
  private readonly router = inject(Router);
  readonly #t = injectT();

  /**
   * Returns true when the URL is a credential endpoint where errors must NOT
   * show a toast — the caller (login/register form) handles the error itself.
   *
   *  /api/Users/identity/* → login, logout, security stamp (MapIdentityApi)
   *  /api/Users/register   → user registration
   *
   * Uses URL parsing so substring matches like "/register-device" cannot cause
   * false positives (same strategy as isIdentityEndpoint in auth.interceptor).
   *
   * NOTE: 401 redirect is NOT handled here — auth.interceptor owns that entirely
   * via authService.logout(). This service only suppresses toasts for credential flows.
   */
  private isCredentialEndpoint(url: string): boolean {
    try {
      const path = new URL(url, location.origin).pathname;
      return (
        path.startsWith('/api/Users/identity/') ||
        path === '/api/Users/register' ||
        path === '/api/Users/login'
      );
    } catch {
      return false;
    }
  }

  public handle(
    error: HttpErrorResponse,
    parsedBody: Partial<ProblemDetails>,
    url: string,
    suppressToast: boolean,
  ): void {
    const isAccountRequest = this.isCredentialEndpoint(url);
    const title = parsedBody.title;
    const detail = parsedBody.detail ?? '';

    // Helper for showing toast
    const showToast = (d: string, t: string) => {
      if (!isAccountRequest && !suppressToast) {
        this.msg.error(d, t);
      }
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
        // Subscription inactive - redirect only (banner shows message)
        // Single source of truth: SubscriptionStore generates all subscription messages
        this.router.navigate(['/payment']);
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
        this.dialog.show(this.#t('errors.internalError'), detail, 'error');
        break;

      case HttpStatusCode.ServiceUnavailable: // 503
        this.dialog.show(
          this.#t('errors.serviceUnavailable'),
          detail || this.#t('errors.serviceUnavailableDetail'),
          'warn',
        );
        break;

      default:
        this.handleUnknownError(error, title ?? undefined, detail);
        break;
    }
  }

  private handleUnknownError(
    error: HttpErrorResponse,
    defaultTitle: string | undefined,
    detail: string,
  ): void {
    const isNetworkError = error.status === 0;
    const title = isNetworkError
      ? this.#t('errors.networkError')
      : (defaultTitle ?? this.#t('errors.error'));
    const effectiveDetail =
      (detail && detail.trim().length > 0 ? detail : '') ||
      (error.message && error.message.trim().length > 0 ? error.message : '') ||
      this.#t('errors.unexpectedError');
    const msg = isNetworkError ? this.#t('errors.networkDetail') : effectiveDetail;
    this.dialog.show(title, msg, 'error');
  }
}
