import { HttpStatusCode } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthManager } from '@core/auth';
import { injectT } from '@core/i18n';
import { ErrorStore } from '@core/state';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { Button } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Password } from 'primeng/password';
import { environment } from '../../../../environments/environment';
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
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly authService = inject(AuthManager);
  private readonly router = inject(Router);
  readonly errorStore = inject(ErrorStore);
  private readonly route = inject(ActivatedRoute);

  /** Self-registration flag — hides the "create account" link while sign-up is sales-led. */
  protected readonly registrationEnabled = environment.registrationEnabled;

  // Form state
  readonly loading = signal(false);

  // Reactive form with validation
  readonly loginForm = this.fb.group({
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

    const { email, password } = this.loginForm.getRawValue();

    // Guard for the edge case where the observable completes without emitting a value.
    // Can't use finalize() instead — it fires on success too, which would clear the spinner
    // before navigation and cause a visual flash between routes.
    let profileReceived = false;

    this.authService.login({ email, password }).subscribe({
      next: () => {
        profileReceived = true;
        // Redirect to returnUrl after login, falling back to /home.
        // Validate that returnUrl is a safe relative path to prevent open-redirect attacks.
        const raw = this.route.snapshot.queryParamMap.get('returnUrl');
        const returnUrl =
          raw && raw.startsWith('/') && !raw.startsWith('//') && !raw.includes('://')
            ? raw
            : '/home';
        // Do NOT set loading to false here on success — component is destroyed after navigation.
        // Clearing it early causes a visible gap between spinner disappearing and new route rendering.
        // On failure (guard blocks navigation), clear loading so the user is not stuck.
        void this.router.navigateByUrl(returnUrl).then(
          (navigated) => {
            if (!navigated) this.loading.set(false);
          },
          () => this.loading.set(false),
        );
      },
      error: (error) => {
        this.loading.set(false);
        if (error.status === HttpStatusCode.Unauthorized) {
          this.errorStore.setFromParsed({
            title: this.t('authPage.errorTitle'),
            detail: this.t('authPage.invalidCredentials'),
          });
        } else {
          this.errorStore.setFromParsed({
            title: this.t('authPage.errorTitle'),
            detail: this.t('authPage.loginError'),
          });
        }
      },
      complete: () => {
        // Guard: stream completed without a value — release the spinner.
        if (!profileReceived) this.loading.set(false);
      },
    });
  }
}
