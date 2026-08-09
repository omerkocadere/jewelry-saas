import { Component, inject, linkedSignal, model, output } from '@angular/core';
import { email, form, maxLength } from '@angular/forms/signals';
import type { CreateSuperAdminCommand } from '@core/api/models';
import { UsersService } from '@core/api/users/users.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, newPassword, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputPassword } from 'primeng/inputpassword';
import { InputText } from 'primeng/inputtext';

@Component({
  selector: 'app-super-admin-form-dialog',
  imports: [AppDialog, FloatLabel, InputPassword, InputText, SIGNAL_FORM],
  templateUrl: './super-admin-form-dialog.html',
})
export class SuperAdminFormDialog {
  private readonly api = inject(UsersService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly saved = output<void>();

  /**
   * Emptied every time the dialog opens. The component stays mounted between accounts, so without
   * this the next super admin would be created on top of the previous one's details.
   */
  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({ email: '', firstName: '', lastName: '', password: '' }),
  });

  protected readonly superAdminForm = form(
    this.draft,
    (path) => {
      // Mirrors `CreateSuperAdminCommandValidator` field for field. The 50-character ceilings are
      // its `MaximumLength(50)`; the old form only wrote them as a `maxlength` attribute, which
      // `[formField]` now owns, so they belong here.
      requiredWhenTouched(path.email);
      email(path.email);
      maxLength(path.email, 50);

      requiredWhenTouched(path.firstName);
      maxLength(path.firstName, 50);

      requiredWhenTouched(path.lastName);
      maxLength(path.lastName, 50);

      // `NotEmpty().MinimumLength(6)` there, and the same six `IdentityServiceExtensions` enforces.
      newPassword(path.password);
    },
    {
      submission: {
        action: async (field) => {
          const command: CreateSuperAdminCommand = this.draft();

          const failure = await submitToApi(field, (o) => this.api.createSuperAdmin(command, o));
          if (failure) return failure;

          this.toast.success(this.t('platformUsers.createSuccess'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
