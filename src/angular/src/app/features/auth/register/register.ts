import { Component, inject, signal, viewChild } from '@angular/core';
import {
  email,
  form,
  FormField,
  FormRoot,
  maxLength,
  minLength,
  required,
} from '@angular/forms/signals';
import { Router, RouterLink } from '@angular/router';
import type { DisplayCurrency, RegisterUserCommand } from '@core/api/models';
import { UsersService } from '@core/api/users/users.service';
import { AuthManager } from '@core/auth';
import { injectT } from '@core/i18n';
import { CURRENCY_OPTIONS } from '@shared/constants/currency.constants';
import { Turnstile } from '@shared/components/turnstile/turnstile';
import { FieldError, matches, submitToApi } from '@shared/forms';
import { ButtonDirective } from 'primeng/button';
import { Divider } from 'primeng/divider';
import { FloatLabel } from 'primeng/floatlabel';
import { InputPassword } from 'primeng/inputpassword';
import { InputText } from 'primeng/inputtext';
import { SelectButton } from 'primeng/selectbutton';
import { AuthCard } from '../auth-card/auth-card';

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
    FormField,
    FormRoot,
    FieldError,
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
      required(path.tenantName);
      minLength(path.tenantName, 2);
      maxLength(path.tenantName, 200);

      required(path.storeName);
      minLength(path.storeName, 2);
      maxLength(path.storeName, 200);

      required(path.email);
      email(path.email);
      maxLength(path.email, 256);

      required(path.password);
      minLength(path.password, 6);

      required(path.confirmPassword);
      matches(path.confirmPassword, path.password, 'passwordMismatch');

      required(path.preferredCurrency);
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
