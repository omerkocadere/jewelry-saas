import { Component, inject, signal } from '@angular/core';
import {
  AbstractControl,
  FormBuilder,
  FormGroup,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Button } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Password } from 'primeng/password';
import { switchMap } from 'rxjs';
import { Client, LoginRequest, RegisterUserCommand } from '../../../core/api/api-client';
import { AuthService } from '../../../core/auth/auth.service';

import { SessionStore } from '@core/state';
import { ErrorStore } from '../../../core/ui/error.store';
import { FieldErrors } from '../../../shared/components/field-errors/field-errors';
import { AuthCard } from '../auth-card/auth-card';

/**
 * Custom validator to check if password and confirmPassword match.
 */
function passwordMatchValidator(control: AbstractControl): ValidationErrors | null {
  const password = control.get('password');
  const confirmPassword = control.get('confirmPassword');

  if (!password || !confirmPassword) {
    return null;
  }

  if (password.value !== confirmPassword.value) {
    confirmPassword.setErrors({ passwordMismatch: true });
    return { passwordMismatch: true };
  }

  // Clear passwordMismatch error if passwords match (but keep other errors)
  const errors = confirmPassword.errors;
  if (errors?.['passwordMismatch']) {
    delete errors['passwordMismatch'];
    confirmPassword.setErrors(Object.keys(errors).length ? errors : null);
  }

  return null;
}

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
  ],
  templateUrl: './register.html',
  styleUrl: './register.css',
})
export class Register {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly apiClient = inject(Client);
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);
  readonly errorStore = inject(ErrorStore);

  // Form state
  readonly loading = signal(false);

  // Reactive form with validation
  readonly registerForm: FormGroup = this.fb.group(
    {
      storeName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
      email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
      password: ['', [Validators.required, Validators.minLength(6)]],
      confirmPassword: ['', [Validators.required]],
    },
    { validators: passwordMatchValidator }
  );

  /**
   * Handle form submission.
   * 1. Register user with store
   * 2. Auto-login with same credentials
   * 3. Navigate to dashboard
   */
  onSubmit(): void {
    // Mark all fields as touched to show validation errors
    this.registerForm.markAllAsTouched();

    if (this.registerForm.invalid) {
      return;
    }

    this.loading.set(true);
    this.errorStore.clearErrors();

    const registerCommand: RegisterUserCommand = { ...this.registerForm.value };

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
        // Fetch user profile to get roles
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
          // Check if it's a 409 authentication error
          if (error.status === 409) {
            // Add error to store
            this.errorStore.setFromParsed(error.result);
          }
          // Other errors are handled by the error interceptor
        },
      });
  }
}
