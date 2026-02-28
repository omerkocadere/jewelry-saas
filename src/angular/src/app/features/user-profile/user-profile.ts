import { Component, inject, linkedSignal, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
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
import { finalize } from 'rxjs';
import { InfoRequest, UpdateUserProfileCommand, UsersClient } from '../../core/api/api-client';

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
  private readonly fb = inject(FormBuilder);
  private readonly apiClient = inject(UsersClient);
  private readonly messageHelper = inject(ToastHelper);
  private readonly authService = inject(AuthService);
  private readonly sessionStore = inject(SessionStore);
  private readonly languageService = inject(LanguageService);
  readonly errorStore = inject(ErrorStore);
  protected readonly t = injectT();

  readonly profileLoading = signal(false);
  readonly passwordResetLoading = signal(false);

  /** Active language signal exposed for the template. */
  readonly currentLang = this.languageService.currentLang;

  /** Language options — labels always in native language, never translated. */
  readonly languageOptions: { label: string; value: SupportedLang; flag: string }[] = [
    { label: 'Türkçe', value: 'tr', flag: '🇹🇷' },
    { label: 'English', value: 'en', flag: '🇺🇸' },
    { label: 'Deutsch', value: 'de', flag: '🇩🇪' },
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

    const emailChanged = form.value.email !== this.userProfile()?.email;

    this.apiClient
      .updateProfile(command)
      .pipe(finalize(() => this.profileLoading.set(false)))
      .subscribe({
        next: () => {
          if (emailChanged) {
            this.messageHelper.info(this.t('profilePage.emailChanged'));
            // Logout user (email change invalidates tokens)
            // this.authService.logout();
          } else {
            this.messageHelper.success(this.t('profilePage.updateSuccess'));
            // Single API call: Updates SessionStore, which auto-updates userProfile signal & form
            this.authService.fetchCurrentUserProfile().subscribe();
          }
        },
      });
  }

  /**
   * Called when the user picks a language from the language selector.
   * Persists to the backend first, then reloads the page via LanguageService.
   * Saving first prevents syncFromProfile() from reverting the change after reload.
   */
  onLanguageChange(lang: SupportedLang): void {
    const profile = this.userProfile();
    // Build a minimal update command carrying only the language change.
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
          this.messageHelper.info(this.t('profilePage.passwordChanged'));
          // Logout user (SecurityStamp invalidated all tokens)
          // this.authService.logout();
        },
      });
  }
}
