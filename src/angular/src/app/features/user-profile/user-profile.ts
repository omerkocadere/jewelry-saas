import { Component, inject, linkedSignal, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AuthService } from '@core/auth';
import { LanguageService, SupportedLang, injectT } from '@core/i18n';
import { ToastHelper } from '@core/services';
import { SessionStore } from '@core/state/session.store';
import { ErrorStore } from '@core/ui';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { PageHeaderComponent } from '@shared/ui';
import { matchValidator } from '@shared/validators';
import { Button } from 'primeng/button';
import { Card } from 'primeng/card';
import { FloatLabel } from 'primeng/floatlabel';
import { InputMask } from 'primeng/inputmask';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Password } from 'primeng/password';
import { finalize, switchMap, tap } from 'rxjs';
import {
  DisplayCurrency,
  InfoRequest,
  SettingsClient,
  UpdateTenantCurrencyCommand,
  UpdateUserProfileCommand,
  UsersClient,
} from '../../core/api/api-client';

@Component({
  selector: 'app-user-profile',
  imports: [
    ReactiveFormsModule,
    Button,
    Card,
    FloatLabel,
    InputText,
    InputMask,
    Password,
    Message,
    FieldErrors,
    PageHeaderComponent,
  ],
  templateUrl: './user-profile.html',
  styleUrl: './user-profile.css',
})
export class UserProfile {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly apiClient = inject(UsersClient);
  private readonly settingsClient = inject(SettingsClient);
  private readonly messageHelper = inject(ToastHelper);
  private readonly authService = inject(AuthService);
  private readonly sessionStore = inject(SessionStore);
  private readonly languageService = inject(LanguageService);
  readonly errorStore = inject(ErrorStore);
  protected readonly t = injectT();

  readonly profileLoading = signal(false);
  readonly passwordResetLoading = signal(false);
  readonly pendingCurrency = signal<DisplayCurrency | null>(null);

  /** Active language signal exposed for the template. */
  readonly currentLang = this.languageService.currentLang;

  /** Active currency signal — drives active state of currency buttons. */
  readonly currentCurrency = this.sessionStore.tenantCurrency;

  /** Language options — labels always in native language, never translated. */
  readonly languageOptions: { label: string; value: SupportedLang; flagCode: string }[] = [
    { label: 'Türkçe', value: 'tr-TR', flagCode: 'tr' },
    { label: 'English', value: 'en-US', flagCode: 'us' },
    { label: 'Deutsch', value: 'de-DE', flagCode: 'de' },
  ];

  /** Currency options — labels include symbol for clarity. */
  readonly currencyOptions: { label: string; value: DisplayCurrency; flagCode: string }[] = [
    { label: '₺ Türk Lirası', value: 'TRY', flagCode: 'tr' },
    { label: '$ US Dollar', value: 'USD', flagCode: 'us' },
    { label: '€ Euro', value: 'EUR', flagCode: 'de' },
  ];

  // Single source of truth: SessionStore's user signal (no API call on init!)
  protected readonly userProfile = this.sessionStore.user;

  // Profile form (firstName, lastName, phoneNumber, email) - CORRECTED: Email is part of profile
  readonly profileForm = linkedSignal({
    source: this.userProfile,
    computation: (profile) => {
      if (!profile) {
        return this.fb.group({
          firstName: ['', [Validators.required, Validators.maxLength(100)]],
          lastName: ['', [Validators.required, Validators.maxLength(100)]],
          phoneNumber: ['', [Validators.maxLength(50)]],
          email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
        });
      }

      return this.fb.group({
        firstName: [profile.firstName, [Validators.required, Validators.maxLength(100)]],
        lastName: [profile.lastName, [Validators.required, Validators.maxLength(100)]],
        phoneNumber: [profile.phoneNumber || '', [Validators.maxLength(50)]],
        email: [profile.email, [Validators.required, Validators.email, Validators.maxLength(256)]],
      });
    },
  });

  // Password reset form (separate from profile) - WITH CONFIRMATION
  readonly passwordResetForm = this.fb.group(
    {
      oldPassword: ['', [Validators.required, Validators.minLength(6)]],
      password: ['', [Validators.required, Validators.minLength(6)]],
      confirmPassword: ['', [Validators.required, Validators.minLength(6)]],
    },
    { validators: matchValidator('password', 'confirmPassword', 'passwordMismatch') },
  );

  onProfileSubmit(): void {
    const form = this.profileForm();
    if (form.invalid) {
      form.markAllAsTouched();
      return;
    }

    this.profileLoading.set(true);

    const command: UpdateUserProfileCommand = {
      firstName: form.value.firstName!,
      lastName: form.value.lastName!,
      phoneNumber: form.value.phoneNumber || null,
      email: form.value.email!,
      preferredLanguage: this.userProfile()?.preferredLanguage ?? null,
    };

    this.apiClient
      .updateProfile(command)
      .pipe(
        tap(() => this.messageHelper.success(this.t('profilePage.updateSuccess'))),
        switchMap(() => this.authService.fetchCurrentUserProfile()),
        tap(() => this.authService.broadcastSessionUpdate()),
        finalize(() => this.profileLoading.set(false)),
      )
      .subscribe({
        error: () => this.messageHelper.error(this.t('profilePage.updateError')),
      });
  }

  /**
   * Called when the user picks a language from the language selector.
   * Persists to the backend first, then reloads the page via LanguageService.
   * Saving first prevents syncFromProfile() from reverting the change after reload.
   */
  onLanguageChange(lang: SupportedLang): void {
    if (lang === this.currentLang()) return;

    const profile = this.userProfile();
    // Backend expects full BCP47 language tags ('tr-TR', 'en-US', 'de-DE'); pass through as-is.
    const command: UpdateUserProfileCommand = {
      firstName: profile?.firstName ?? '',
      lastName: profile?.lastName ?? '',
      phoneNumber: profile?.phoneNumber ?? null,
      email: profile?.email ?? '',
      preferredLanguage: lang,
    };
    // Save to backend; reload on both success and error so localStorage always wins.
    this.apiClient.updateProfile(command).subscribe({
      next: () => this.languageService.setLanguage(lang),
      error: () => this.languageService.setLanguage(lang),
    });
  }

  /**
   * Called when the user picks a currency from the currency selector.
   * Persists to the backend, then refreshes the session so the new preference
   * is immediately reflected in product price displays.
   */
  onCurrencyChange(currency: DisplayCurrency): void {
    if (currency === this.sessionStore.tenantCurrency()) return;

    this.pendingCurrency.set(currency);

    const request: UpdateTenantCurrencyCommand = { currency };

    this.settingsClient
      .updateCurrency(request)
      .pipe(
        tap(() => this.messageHelper.success(this.t('profilePage.currencySaved'))),
        switchMap(() => this.authService.fetchCurrentUserProfile()),
        tap(() => this.authService.broadcastSessionUpdate()),
        finalize(() => this.pendingCurrency.set(null)),
      )
      .subscribe({
        error: () => this.messageHelper.error(this.t('profilePage.currencyUpdateError')),
      });
  }

  onPasswordResetSubmit(): void {
    if (this.passwordResetForm.invalid) {
      this.passwordResetForm.markAllAsTouched();
      return;
    }

    const values = this.passwordResetForm.value;

    this.passwordResetLoading.set(true);

    const request: InfoRequest = {
      newEmail: undefined,
      newPassword: values.password!,
      oldPassword: values.oldPassword!,
    };

    this.apiClient
      .infoPOST(request)
      .pipe(finalize(() => this.passwordResetLoading.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success(this.t('profilePage.passwordChanged'));
          // Logout user (SecurityStamp invalidated all tokens)
          this.authService.logout();
        },
      });
  }
}
