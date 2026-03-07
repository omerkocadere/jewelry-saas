import { HttpStatusCode } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LoginRequest } from '@core/api/api-client';
import { AuthService } from '@core/auth';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ErrorStore } from '@core/ui';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { Button } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Password } from 'primeng/password';
import { AuthCard } from '../auth-card/auth-card';

@Component({
  selector: 'app-login',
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
  ],
  templateUrl: './login.html',
})
export class Login {
  protected readonly t = injectT();
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);
  readonly errorStore = inject(ErrorStore);

  // Form state
  readonly loading = signal(false);

  // Reactive form with validation
  readonly loginForm: FormGroup = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required]],
  });

  /**
   * Handle form submission.
   */
  onSubmit(): void {
    this.loginForm.markAllAsTouched();

    if (this.loginForm.invalid) {
      return;
    }

    this.loading.set(true);
    this.errorStore.clearErrors();

    const loginRequest: LoginRequest = {
      email: this.loginForm.value.email,
      password: this.loginForm.value.password,
      twoFactorCode: undefined,
      twoFactorRecoveryCode: undefined,
    };

    this.authService.login(loginRequest).subscribe({
      next: () => {
        // Redirect SuperAdmin to admin dashboard, others to home
        // Do NOT set loading to false here — component is destroyed after navigation completes.
        // Clearing it early causes a visible gap between spinner disappearing and new route rendering.
        if (this.sessionStore.isSuperAdmin()) {
          this.router.navigate(['/platform/dashboard']);
        } else {
          this.router.navigate(['/home']);
        }
      },
      error: (error) => {
        this.loading.set(false);
        if (error.status === HttpStatusCode.Unauthorized) {
          this.errorStore.setFromParsed({
            title: this.t('authPage.errorTitle'),
            detail: this.t('authPage.invalidCredentials'),
          });
        } else {
          // Profile fetch or other errors
          this.errorStore.setFromParsed({
            title: this.t('authPage.errorTitle'),
            detail: this.t('authPage.loginError'),
          });
        }
      },
    });
  }
}
