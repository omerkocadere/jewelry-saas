import { Component, inject, linkedSignal, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AuthManager } from '@core/auth';
import { LanguageManager, SupportedLang, injectT } from '@core/i18n';
import { ErrorStore } from '@core/state';
import { SessionStore } from '@core/state/session.store';
import { ToastHelper } from '@core/ui';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { PageHeader } from '@shared/ui';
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
  InfoRequest,
  UpdateUserLanguageCommand,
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
    PageHeader,
  ],
  templateUrl: './user-profile.html',
  styleUrl: './user-profile.css',
})
export class UserProfile {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly apiClient = inject(UsersClient);
  private readonly messageHelper = inject(ToastHelper);
  private readonly authService = inject(AuthManager);
  private readonly sessionStore = inject(SessionStore);
  private readonly language = inject(LanguageManager);
  readonly errorStore = inject(ErrorStore);
  protected readonly t = injectT();

  readonly profileLoading = signal(false);
  readonly passwordResetLoading = signal(false);
  readonly pendingLang = signal<SupportedLang | null>(null);

  readonly currentLang = this.language.currentLang;

  readonly languageOptions: { label: string; value: SupportedLang; flagCode: string }[] = [
    { label: 'Türkçe', value: 'tr-TR', flagCode: 'tr' },
    { label: 'English', value: 'en-US', flagCode: 'us' },
    { label: 'Deutsch', value: 'de-DE', flagCode: 'de' },
  ];

  // Single source of truth: SessionStore's user signal (no API call on init!)
  protected readonly userProfile = this.sessionStore.user;

  readonly profileForm = linkedSignal({
    source: this.userProfile,
    computation: (profile) =>
      this.fb.group({
        firstName: [profile?.firstName ?? '', [Validators.required, Validators.maxLength(50)]],
        lastName: [profile?.lastName ?? '', [Validators.required, Validators.maxLength(50)]],
        phoneNumber: [profile?.phoneNumber ?? '', [Validators.maxLength(50)]],
        email: [
          profile?.email ?? '',
          [Validators.required, Validators.email, Validators.maxLength(50)],
        ],
      }),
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
    this.errorStore.clearErrors();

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
        switchMap(() => this.authService.fetchCurrentUserProfile()),
        tap(() => {
          this.authService.broadcastSessionUpdate();
          this.messageHelper.success(this.t('profilePage.updateSuccess'));
        }),
        finalize(() => this.profileLoading.set(false)),
      )
      .subscribe({
        error: () => this.messageHelper.error(this.t('profilePage.updateError')),
      });
  }

  onLanguageChange(lang: SupportedLang): void {
    if (lang === this.currentLang()) return;

    this.errorStore.clearErrors();
    this.pendingLang.set(lang);
    const command: UpdateUserLanguageCommand = { language: lang };
    this.apiClient
      .updateLanguage(command)
      .pipe(finalize(() => this.pendingLang.set(null)))
      .subscribe({
        next: () => this.language.setLanguage(lang),
        error: () => this.messageHelper.error(this.t('profilePage.languageSaveError')),
      });
  }

  onPasswordResetSubmit(): void {
    this.errorStore.clearErrors();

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
          this.authService.logout();
        },
        error: () => this.messageHelper.error(this.t('profilePage.updateError')),
      });
  }
}
