import { Component, inject, signal } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { switchMap } from 'rxjs';
import { Button } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Password } from 'primeng/password';
import { LoginRequest } from '../../../core/api/api-client';
import { AuthService } from '../../../core/auth/auth.service';
import { SessionStore } from '../../../core/auth/session.store';
import { ErrorStore } from '../../../core/ui/error.store';
import { AuthCard } from '../auth-card/auth-card';
import { FieldErrors } from '../../../shared/components/field-errors/field-errors';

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

    this.authService
      .login(loginRequest)
      .pipe(
        // After login, fetch user profile to get roles
        switchMap(() => this.authService.fetchCurrentUser())
      )
      .subscribe({
        next: () => {
          this.loading.set(false);
          // Redirect SuperAdmin to admin dashboard, others to home
          if (this.sessionStore.isSuperAdmin()) {
            this.router.navigate(['/admin/dashboard']);
          } else {
            this.router.navigate(['/home']);
          }
        },
        error: (error) => {
          this.loading.set(false);
          // Check if it's a 401 authentication error
          if (error.status === 401) {
            this.errorStore.setFromParsed({
              title: 'Hata',
              detail: 'Geçersiz e-posta veya şifre. Lütfen tekrar deneyin.',
            });
          }
          // Other errors are handled by the error interceptor
        },
      });
  }
}
