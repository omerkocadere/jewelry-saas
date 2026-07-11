import { Component, inject, signal, viewChild } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import {
  ApiException,
  DisplayCurrency,
  LoginRequest,
  RegisterUserCommand,
  UsersClient,
} from '@core/api/api-client';
import { AuthManager } from '@core/auth';
import { injectT } from '@core/i18n';
import { ErrorStore, SessionStore } from '@core/state';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { matchValidator } from '@shared/validators';
import { Button } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Password } from 'primeng/password';
import { SelectButton } from 'primeng/selectbutton';
import { switchMap } from 'rxjs';
import { Turnstile } from '@shared/components/turnstile/turnstile';
import { AuthCard } from '../auth-card/auth-card';

@Component({
  selector: 'app-register',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    Button,
    FloatLabel,
    InputText,
    Message,
    Password,
    AuthCard,
    FieldErrors,
    SelectButton,
    Turnstile,
  ],
  templateUrl: './register.html',
  styleUrl: './register.css',
})
export class Register {
  protected readonly t = injectT();
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly authService = inject(AuthManager);
  private readonly apiClient = inject(UsersClient);
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);
  readonly errorStore = inject(ErrorStore);

  // Form state
  readonly loading = signal(false);

  // Turnstile bot-check token — the submit button stays disabled until the widget resolves it.
  readonly turnstileToken = signal<string | null>(null);
  private readonly turnstile = viewChild(Turnstile);

  readonly currencyOptions: { label: string; value: DisplayCurrency }[] = [
    { label: '₺ TRY', value: 'TRY' },
    { label: '$ USD', value: 'USD' },
    { label: '€ EUR', value: 'EUR' },
  ];

  // Reactive form with validation
  readonly registerForm = this.fb.group(
    {
      tenantName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
      storeName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
      email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
      password: ['', [Validators.required, Validators.minLength(6)]],
      confirmPassword: ['', [Validators.required]],
      preferredCurrency: ['TRY' as DisplayCurrency, [Validators.required]],
    },
    { validators: matchValidator('password', 'confirmPassword', 'passwordMismatch') },
  );

  /**
   * Handle form submission.
   * 1. Register user with store
   * 2. Auto-login with same credentials
   * 3. Navigate to dashboard
   */
  onSubmit(): void {
    if (this.registerForm.invalid) {
      this.registerForm.markAllAsTouched();
      return;
    }

    this.loading.set(true);
    this.errorStore.clearErrors();

    const formValue = this.registerForm.value;

    const registerCommand: RegisterUserCommand = {
      tenantName: formValue.tenantName!,
      storeName: formValue.storeName!,
      email: formValue.email!,
      password: formValue.password!,
      preferredCurrency: formValue.preferredCurrency!,
      firstName: undefined,
      lastName: undefined,
      turnstileToken: this.turnstileToken() ?? undefined,
    };

    // Register, then auto-login, then fetch user profile
    this.apiClient
      .registerUser(registerCommand)
      .pipe(
        // After successful registration, login with same credentials
        switchMap(() => {
          const loginRequest: LoginRequest = {
            email: registerCommand.email,
            password: registerCommand.password,
            twoFactorCode: undefined,
            twoFactorRecoveryCode: undefined,
          };
          return this.authService.login(loginRequest);
        }),
      )
      .subscribe({
        next: () => {
          // Redirect SuperAdmin to admin dashboard, others to home
          // Do NOT set loading to false here on success — component is destroyed after navigation.
          // Clearing it early causes a visible gap between spinner disappearing and new route rendering.
          // On failure (guard blocks navigation), clear loading so the user is not stuck.
          const target = this.sessionStore.isSuperAdmin() ? ['/admin/dashboard'] : ['/home'];
          void this.router.navigate(target).then(
            (navigated) => {
              if (!navigated) this.loading.set(false);
            },
            () => this.loading.set(false),
          );
        },
        error: (error: ApiException) => {
          this.loading.set(false);
          // Turnstile tokens are single-use — refresh the widget so the retry gets a fresh one.
          this.turnstileToken.set(null);
          this.turnstile()?.reset();
          this.errorStore.setFromParsed(error.result);
        },
      });
  }
}
