import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { inject, Service } from '@angular/core';
import { Router } from '@angular/router';
import { ErrorCodes } from '@core/constants';
import { injectT } from '@core/i18n';
import { GlobalDialogHelper, ToastHelper } from '@core/ui';
import type { AlertSeverity } from '@core/constants';
import type { ErrorSuppression } from '../http-context';
import type { ApiProblem } from './http-utils';

/**
 * One line, because a toast has no room for a per-field layout — but separated, so three failed
 * fields do not read as one run-on sentence.
 */
const flattenFieldErrors = (errors: NonNullable<ApiProblem['errors']>): string =>
  Object.values(errors).flat().join(' · ');

@Service()
export class ApiErrorHandler {
  readonly #toast = inject(ToastHelper);
  readonly #dialog = inject(GlobalDialogHelper);
  readonly #router = inject(Router);
  readonly #t = injectT();

  handle(
    error: HttpErrorResponse,
    parsedBody: ApiProblem,
    suppression: ErrorSuppression = 'none',
  ): void {
    const detail = parsedBody.detail ?? '';

    const showToast = (body: string, title: string) => {
      if (suppression !== 'all') this.#toast.error(body, title);
    };

    const showDialog = (title: string, body: string, severity?: AlertSeverity) => {
      if (suppression === 'all') return;
      if (severity) this.#dialog.show(title, body, severity);
      else this.#dialog.showError(title, body);
    };

    switch (error.status) {
      case HttpStatusCode.BadRequest: // 400
        // Most screens have no error branch, so field messages are flattened into a toast rather
        // than dropped — unless the caller renders them itself, which is what `fields` means.
        if (!parsedBody.errors) {
          showToast(detail, this.#t('errors.validationTitle'));
        } else if (suppression === 'none') {
          showToast(flattenFieldErrors(parsedBody.errors), this.#t('errors.validationTitle'));
        }
        break;

      case HttpStatusCode.Unauthorized: // 401
        // auth.interceptor owns 401 alone: clear session, log out, redirect, broadcast cross-tab.
        // It runs after this one, so anything here would half-log-out the user. That silence is
        // also what leaves a rejected sign-in to the login form, which is the one failure it owns.
        break;

      case HttpStatusCode.PaymentRequired: // 402
        // Redirect only — the /payment banner carries the wording, for every role. `void` because a
        // cancelled navigation is nothing this handler can act on, and an unhandled rejection out of
        // an interceptor is worse than none. A TV never gets here: the server's subscription gate
        // leaves a screen's own routes alone, and a paused tenant's TV hears a 403 it shows itself.
        void this.#router.navigate(['/payment']);
        break;

      case HttpStatusCode.Forbidden: // 403
        // A suspended tenant may still read, so no redirect here — just say why the write failed.
        if (parsedBody.code === ErrorCodes.SUBSCRIPTION_SUSPENDED_WRITE_ATTEMPT) {
          showToast(this.#t('errors.suspendedWrite'), this.#t('errors.restrictedAccess'));
        } else {
          showToast(detail || this.#t('errors.forbidden'), this.#t('errors.accessDenied'));
        }
        break;

      case HttpStatusCode.NotFound: // 404
        showToast(detail, this.#t('errors.notFound'));
        break;

      case HttpStatusCode.Conflict: // 409
        // An identification demand is a question, not a failure: the till, the quick sale and the collection dialog
        // answer it with a dialog of their own, and a toast headed "İşlem yapılamadı" over that dialog's title is
        // the wrong thing to say to a customer standing at the counter. What carries the demand is the body's
        // `identification` — which only a demand has — so this needs no list of codes.
        if (!parsedBody.identification) showToast(detail, this.#t('errors.conflict'));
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

      default: {
        const unknown = this.#unknownError(error, parsedBody.title ?? undefined, detail);
        showDialog(unknown.title, unknown.detail);
        break;
      }
    }
  }

  /**
   * Status 0 means the browser never reached the server, so there is no body to quote — it gets its
   * own wording. Everything else falls back through the body, then the transport error, then a
   * generic line, because an empty dialog tells the user nothing.
   */
  #unknownError(error: HttpErrorResponse, bodyTitle: string | undefined, detail: string) {
    if (error.status === 0) {
      return { title: this.#t('errors.networkError'), detail: this.#t('errors.networkDetail') };
    }

    return {
      title: bodyTitle ?? this.#t('errors.error'),
      detail: detail.trim() || error.message.trim() || this.#t('errors.unexpectedError'),
    };
  }
}
