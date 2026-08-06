import { Component, inject, signal, viewChild } from '@angular/core';
import { apply, email, form, maxLength, schema } from '@angular/forms/signals';
import { Router, RouterLink } from '@angular/router';
import type { DisplayCurrency, RegisterUserCommand } from '@core/api/models';
import { UsersService } from '@core/api/users/users.service';
import { AuthManager } from '@core/auth';
import { injectT } from '@core/i18n';
import { CURRENCY_OPTIONS } from '@shared/constants/currency.constants';
import { Turnstile } from './turnstile/turnstile';
import { SIGNAL_FORM, matches, newPassword, requiredWhenTouched, submitToApi } from '@shared/forms';
import { ButtonDirective } from 'primeng/button';
import { Divider } from 'primeng/divider';
import { FloatLabel } from 'primeng/floatlabel';
import { InputPassword } from 'primeng/inputpassword';
import { InputText } from 'primeng/inputtext';
import { SelectButton } from 'primeng/selectbutton';
import { AuthCard } from '../auth-card/auth-card';

/**
 * Registration creates a tenant and its first store, and `RegisterUserCommandValidator` names both
 * the same way — `NotEmpty().MaximumLength(200)` — so the rule is written once.
 *
 * No minimum length: the server accepts a one-character name, and a floor the backend never asks
 * for is the UI rejecting valid input on its own authority.
 */
const ORGANISATION_NAME = schema<string>((path) => {
  requiredWhenTouched(path);
  maxLength(path, 200);
});

@Component({
  selector: 'app-register',
  imports: [
    RouterLink,
    ButtonDirective,
    Divider,
    FloatLabel,
    InputText,
    InputPassword,
    AuthCard,
    SelectButton,
    Turnstile,
    SIGNAL_FORM,
  ],
  templateUrl: './register.html',
})
export class Register {
  protected readonly t = injectT();
  private readonly authService = inject(AuthManager);
  private readonly apiClient = inject(UsersService);
  private readonly router = inject(Router);

  /** Turnstile bot-check token — the submit button stays disabled until the widget resolves it. */
  protected readonly turnstileToken = signal<string | null>(null);
  private readonly turnstile = viewChild(Turnstile);

  protected readonly currencyOptions = CURRENCY_OPTIONS;

  private readonly signup = signal({
    tenantName: '',
    storeName: '',
    email: '',
    password: '',
    confirmPassword: '',
    preferredCurrency: 'TRY' as DisplayCurrency,
  });

  protected readonly registerForm = form(
    this.signup,
    (path) => {
      apply(path.tenantName, ORGANISATION_NAME);
      apply(path.storeName, ORGANISATION_NAME);

      requiredWhenTouched(path.email);
      email(path.email);
      maxLength(path.email, 256);

      newPassword(path.password);

      // No length rule on the confirmation — it is correct exactly when it equals the password, and
      // a second "too short" message under it would just double up on the one above.
      requiredWhenTouched(path.confirmPassword);
      matches(path.confirmPassword, path.password, 'passwordMismatch');

      // No rule on the currency. It is seeded to TRY and its `p-selectbutton` is `[allowEmpty]="false"`,
      // which makes clicking the selected option a no-op (`SelectButton.onOptionSelect` returns early),
      // so the field cannot be emptied and a `required` here could never fire.
    },
    {
      submission: {
        action: async (field) => {
          const { tenantName, storeName, email, password, preferredCurrency } = this.signup();

          const command: RegisterUserCommand = {
            tenantName,
            storeName,
            email,
            password,
            preferredCurrency,
            firstName: undefined,
            lastName: undefined,
            turnstileToken: this.turnstileToken() ?? undefined,
          };

          const failure = await submitToApi(field, (o) => this.apiClient.registerUser(command, o));

          if (failure) {
            // Turnstile tokens are single-use — refresh the widget so the retry gets a fresh one.
            this.turnstileToken.set(null);
            this.turnstile()?.reset();
            return failure;
          }

          // The account exists from here on, so nothing below may report registration as failed —
          // that would invite a second attempt, which can only come back "email already in use".
          // `submit()` is called without a catch (`FormRoot.onSubmit`), so an escaping rejection
          // would leave the user on a re-enabled form with no message at all.
          try {
            // A fresh registrant is always provisioned as a TenantAdmin, so home is the only target.
            await this.authService.login({ email, password });
            await this.router.navigate(['/home']);
            return undefined;
          } catch {
            // Only the convenience sign-in failed. Say so on the form and let them use the
            // "Sign in" link rather than silently stranding them here.
            return { kind: 'server', message: this.t('authPage.registeredSignInManually') };
          }
        },
      },
    },
  );
}
