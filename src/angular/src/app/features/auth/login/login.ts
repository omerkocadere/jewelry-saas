import { HttpStatusCode } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { email, form, maxLength } from '@angular/forms/signals';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthManager } from '@core/auth';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM, requiredWhenTouched } from '@shared/forms';
import { ButtonDirective } from 'primeng/button';
import { Divider } from 'primeng/divider';
import { FloatLabel } from 'primeng/floatlabel';
import { InputPassword } from 'primeng/inputpassword';
import { InputText } from 'primeng/inputtext';
import { environment } from '@environments/environment';
import { AuthCard } from '../auth-card/auth-card';

@Component({
  selector: 'app-login',
  imports: [
    RouterLink,
    ButtonDirective,
    Divider,
    FloatLabel,
    InputText,
    InputPassword,
    AuthCard,
    SIGNAL_FORM,
  ],
  templateUrl: './login.html',
})
export class Login {
  protected readonly t = injectT();
  private readonly authService = inject(AuthManager);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  /** Self-registration flag — hides the "create account" link while sign-up is sales-led. */
  protected readonly registrationEnabled = environment.registrationEnabled;

  private readonly credentials = signal({ email: '', password: '' });

  protected readonly loginForm = form(
    this.credentials,
    (path) => {
      requiredWhenTouched(path.email);
      email(path.email);
      // `LoginCommandValidator`'s ceiling. In the schema and not as a template `maxlength`, which
      // Angular rejects outright on a `[formField]` element (NG8022) — the directive writes that
      // property itself, from this rule.
      maxLength(path.email, 256);

      // `required` only. A sign-in password is matched, not authored, so a length rule here would
      // reject a valid old password and advertise the current policy to anyone probing the form.
      requiredWhenTouched(path.password);
    },
    {
      submission: {
        action: async () => {
          try {
            await this.authService.login(this.credentials());
          } catch (error) {
            // 401 is the only failure this form owns. Everything else — a 400, the rate limiter, a
            // dropped connection — already reaches the user through the error interceptor, and an
            // empty result keeps it off the form so Sign in still works on the next press.
            if ((error as { status?: number }).status !== HttpStatusCode.Unauthorized) return [];

            // The rejection belongs to the form as a whole rather than to the email or the password:
            // naming the wrong one would tell an attacker which half they already guessed. An error
            // with no `fieldTree` lands on the form root.
            return { kind: 'credentials', message: this.t('authPage.invalidCredentials') };
          }

          // The session is established, so a navigation failure must not read as a failed sign-in.
          // `returnUrl` comes from the query string and its route can reject — a guard that throws,
          // a lazy chunk that will not load — and `FormRoot.onSubmit` calls `submit()` without a
          // catch, so an escaping rejection would strand the user on a re-enabled login form.
          try {
            await this.router.navigateByUrl(this.returnUrl());
          } catch {
            await this.router.navigate(['/home']);
          }
          return undefined;
        },
      },
    },
  );

  /** Relative same-origin paths only, so `returnUrl` cannot be turned into an open redirect. */
  private returnUrl(): string {
    const raw = this.route.snapshot.queryParamMap.get('returnUrl');
    return raw?.startsWith('/') && !raw.startsWith('//') && !raw.includes('://') ? raw : '/home';
  }
}
