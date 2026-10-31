import { Component, inject, linkedSignal, signal } from '@angular/core';
import { email, form, maxLength } from '@angular/forms/signals';
import { AuthManager } from '@core/auth';
import { PASSWORD_MAX_LENGTH } from '@core/constants';
import { LanguageManager, SupportedLang, injectT } from '@core/i18n';
import { SessionStore } from '@core/state/session.store';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, matches, newPassword, requiredWhenTouched, submitToApi } from '@shared/forms';
import { LanguageSelect, PageHeader } from '@shared/ui';
import { phoneDigits } from '@shared/phone';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { FloatLabel } from 'primeng/floatlabel';
import { InputMaskDirective } from 'primeng/inputmask';
import { InputPassword } from 'primeng/inputpassword';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { finalize } from 'rxjs';
import type {
  ChangePasswordCommand,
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
    LanguageSelect,
    SIGNAL_FORM,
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

  protected readonly pendingLang = signal<SupportedLang | null>(null);

  // Single source of truth: SessionStore's user signal (no API call on init!)
  protected readonly userProfile = this.sessionStore.user;

  /** A SuperAdmin acting as this user: the server refuses the password change, so the card offers none. */
  protected readonly isImpersonating = this.sessionStore.isImpersonating;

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
    // Bounds mirror `UpdateUserProfileCommandValidator`. The phone carries no rule of its own: the
    // field is masked to `(999) 999-9999`, so its value cannot exceed 14 characters and the ten
    // digits `phoneDigits` recovers are already inside the server's limit of 15.
    (path) => {
      requiredWhenTouched(path.firstName);
      maxLength(path.firstName, 50);

      requiredWhenTouched(path.lastName);
      maxLength(path.lastName, 50);

      requiredWhenTouched(path.email);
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

  // Named as `ChangePasswordCommand` names them, so a field the server refuses is the field it
  // lands on: a wrong current password shows under the current password.
  private readonly passwordChange = signal({
    currentPassword: '',
    newPassword: '',
    confirmPassword: '',
  });

  protected readonly passwordForm = form(
    this.passwordChange,
    // Bounds mirror `ChangePasswordCommandValidator`: `newPassword` carries the server's rule for a
    // password being set, and the current one gets only the login's ceiling.
    (path) => {
      // No floor on the current password — it is being matched, not authored. A length rule here
      // would lock anyone whose password predates the six-character policy out of the very screen
      // that would let them fix it, and tell a shoulder-surfer what that policy is.
      requiredWhenTouched(path.currentPassword);
      maxLength(path.currentPassword, PASSWORD_MAX_LENGTH);

      newPassword(path.newPassword);

      requiredWhenTouched(path.confirmPassword);
      matches(path.confirmPassword, path.newPassword, 'passwordMismatch');
    },
    {
      submission: {
        action: async (field) => {
          const { currentPassword, newPassword } = this.passwordChange();
          const command: ChangePasswordCommand = { currentPassword, newPassword };

          const failure = await submitToApi(field, (o) =>
            this.apiClient.changePassword(command, o),
          );
          if (failure) return failure;

          this.messageHelper.success(this.t('profilePage.passwordChanged'));
          this.authService.logout();
          return undefined;
        },
      },
    },
  );

  protected onLanguageChange(lang: SupportedLang): void {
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
