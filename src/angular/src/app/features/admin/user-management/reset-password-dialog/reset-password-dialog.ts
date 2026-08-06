import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { form } from '@angular/forms/signals';
import type { ResetUserPasswordCommand, UserProfileDto } from '@core/api/models';
import { UsersService } from '@core/api/users/users.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, matches, newPassword, requiredWhenTouched, submitToApi } from '@shared/forms';
import { ButtonDirective } from 'primeng/button';
import { Dialog } from 'primeng/dialog';
import { FloatLabel } from 'primeng/floatlabel';
import { InputPassword } from 'primeng/inputpassword';

@Component({
  selector: 'app-reset-password-dialog',
  imports: [Dialog, ButtonDirective, FloatLabel, InputPassword, SIGNAL_FORM],
  templateUrl: './reset-password-dialog.html',
})
export class ResetPasswordDialog {
  private readonly api = inject(UsersService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly user = input.required<UserProfileDto>();
  readonly saved = output<void>();

  protected readonly userName = computed(() => `${this.user().firstName} ${this.user().lastName}`);

  /**
   * Cleared every time the dialog opens — the component stays mounted between users, so without
   * this the next admin to open it would find the previous attempt still typed in.
   */
  private readonly reset = linkedSignal({
    source: this.visible,
    computation: () => ({ password: '', confirmPassword: '' }),
  });

  protected readonly resetForm = form(
    this.reset,
    (path) => {
      // Mirrors `ResetUserPasswordCommandValidator`: `NotEmpty().MinimumLength(6)`.
      newPassword(path.password);

      // No length rule on the confirmation — it is correct exactly when it equals the password, and
      // a second "too short" message under it would just double up on the one above.
      requiredWhenTouched(path.confirmPassword);
      matches(path.confirmPassword, path.password, 'passwordMismatch');
    },
    {
      submission: {
        action: async (field) => {
          const userId = this.user().id.toString();
          const command: ResetUserPasswordCommand = {
            userId,
            newPassword: this.reset().password,
          };

          const failure = await submitToApi(field, (o) =>
            this.api.resetUserPassword(userId, command, o),
          );
          if (failure) return failure;

          this.toast.success(this.t('users.resetPasswordSuccess'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
