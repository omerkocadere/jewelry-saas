import { Component, computed, inject, input, model, output, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { UsersClient, ResetUserPasswordCommand, UserProfileDto } from '@core/api/api-client';
import { ToastHelper } from '@core/services';
import { injectT } from '@core/i18n';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { matchValidator } from '@shared/validators';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputTextModule } from 'primeng/inputtext';
import { Password } from 'primeng/password';
import { finalize } from 'rxjs';

@Component({
  selector: 'app-reset-password-dialog',
  imports: [
    ReactiveFormsModule,
    DialogModule,
    ButtonModule,
    InputTextModule,
    FloatLabelModule,
    FieldErrors,
    Password,
  ],
  templateUrl: './reset-password-dialog.html',
})
export class ResetPasswordDialog {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly api = inject(UsersClient);
  private readonly messageHelper = inject(ToastHelper);
  protected readonly t = injectT();

  visible = model.required<boolean>();
  user = input.required<UserProfileDto>();
  saved = output<void>();

  readonly loading = signal(false);
  readonly userName = computed(() => {
    const userData = this.user();
    return `${userData.firstName} ${userData.lastName}`;
  });

  readonly resetPasswordForm = this.fb.group(
    {
      password: ['', [Validators.required, Validators.minLength(6)]],
      confirmPassword: ['', Validators.required],
    },
    { validators: matchValidator('password', 'confirmPassword', 'passwordMismatch') },
  );

  onSubmit(): void {
    if (this.resetPasswordForm.invalid) {
      this.resetPasswordForm.markAllAsTouched();
      return;
    }

    this.loading.set(true);

    const formValue = this.resetPasswordForm.value;
    const userId = this.user().id.toString();
    const command: ResetUserPasswordCommand = {
      userId: userId,
      newPassword: formValue.password!,
    };

    this.api
      .resetUserPassword(userId, command)
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success(this.t('users.resetPasswordSuccess'));
          this.saved.emit(); // Emit event to parent to refresh user list
          this.visible.set(false);
        },
      });
  }
}
