import { Component, inject, linkedSignal, signal } from '@angular/core';
import {
  email,
  form,
  FormField,
  FormRoot,
  maxLength,
  minLength,
  required,
} from '@angular/forms/signals';
import { AuthManager } from '@core/auth';
import { LanguageManager, SupportedLang, injectT } from '@core/i18n';
import { SessionStore } from '@core/state/session.store';
import { ToastHelper } from '@core/ui';
import { FieldError, matches, submitToApi } from '@shared/forms';
import { PageHeader } from '@shared/ui';
import { phoneDigits } from '@shared/utils/phone';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { FloatLabel } from 'primeng/floatlabel';
import { InputMaskDirective } from 'primeng/inputmask';
import { InputPassword } from 'primeng/inputpassword';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { finalize } from 'rxjs';
import type {
  InfoRequest,
  UpdateUserLanguageCommand,
  UpdateUserProfileCommand,
} from '@core/api/models';
import { UsersService } from '@core/api/users/users.service';

@Component({
  selector: 'app-user-profile',
  imports: [
    ButtonDirective,
    Card,
    FloatLabel,
    InputText,
    InputMaskDirective,
    InputPassword,
    Message,
    PageHeader,
    FormField,
    FormRoot,
    FieldError,
  ],
  templateUrl: './user-profile.html',
})
export class UserProfile {
  private readonly apiClient = inject(UsersService);
  private readonly messageHelper = inject(ToastHelper);
  private readonly authService = inject(AuthManager);
  private readonly sessionStore = inject(SessionStore);
  private readonly language = inject(LanguageManager);
  protected readonly t = injectT();

  readonly pendingLang = signal<SupportedLang | null>(null);

  readonly currentLang = this.language.currentLang;

  readonly languageOptions: { label: string; value: SupportedLang; flagCode: string }[] = [
    { label: 'Türkçe', value: 'tr-TR', flagCode: 'tr' },
    { label: 'English', value: 'en-US', flagCode: 'us' },
    { label: 'Deutsch', value: 'de-DE', flagCode: 'de' },
  ];

  // Single source of truth: SessionStore's user signal (no API call on init!)
  protected readonly userProfile = this.sessionStore.user;

  /** Re-seeded whenever the session profile changes; edits in between stay put. */
  private readonly profile = linkedSignal({
    source: this.userProfile,
    computation: (user) => ({
      firstName: user?.firstName ?? '',
      lastName: user?.lastName ?? '',
      phoneNumber: user?.phoneNumber ?? '',
      email: user?.email ?? '',
    }),
  });

  protected readonly profileForm = form(
    this.profile,
    (path) => {
      required(path.firstName);
      maxLength(path.firstName, 50);

      required(path.lastName);
      maxLength(path.lastName, 50);

      maxLength(path.phoneNumber, 50);

      required(path.email);
      email(path.email);
      maxLength(path.email, 50);
    },
    {
      submission: {
        action: async (field) => {
          const command: UpdateUserProfileCommand = {
            ...this.profile(),
            phoneNumber: phoneDigits(this.profile().phoneNumber),
            preferredLanguage: this.userProfile()?.preferredLanguage ?? null,
          };

          const failure = await submitToApi(field, (o) => this.apiClient.updateProfile(command, o));
          if (failure) return failure;

          // Confirm the save first: it is already committed, and `refreshSession` only re-reads the
          // profile into the session so the header picks up the new name. Letting that rejection
          // escape would swallow the toast — and `FormRoot.onSubmit` does not catch it — leaving a
          // successful save looking like nothing happened.
          this.messageHelper.success(this.t('profilePage.updateSuccess'));
          await this.authService.refreshSession().catch(() => undefined);
          return undefined;
        },
      },
    },
  );

  private readonly passwordChange = signal({
    oldPassword: '',
    password: '',
    confirmPassword: '',
  });

  protected readonly passwordResetForm = form(
    this.passwordChange,
    (path) => {
      required(path.oldPassword);
      minLength(path.oldPassword, 6);

      required(path.password);
      minLength(path.password, 6);

      required(path.confirmPassword);
      matches(path.confirmPassword, path.password, 'passwordMismatch');
    },
    {
      submission: {
        action: async (field) => {
          const { oldPassword, password } = this.passwordChange();
          const request: InfoRequest = { newEmail: undefined, newPassword: password, oldPassword };

          const failure = await submitToApi(field, (o) =>
            this.apiClient.postApiUsersIdentityManageInfo(request, o),
          );
          if (failure) return failure;

          this.messageHelper.success(this.t('profilePage.passwordChanged'));
          this.authService.logout();
          return undefined;
        },
      },
    },
  );

  onLanguageChange(lang: SupportedLang): void {
    if (lang === this.currentLang()) return;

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
}
