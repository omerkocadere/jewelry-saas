import { Component, inject, model, output, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { CreateSuperAdminCommand, UsersClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/services';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { DialogHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputTextModule } from 'primeng/inputtext';
import { Password } from 'primeng/password';
import { finalize } from 'rxjs';

@Component({
  selector: 'app-super-admin-form-dialog',
  imports: [
    ReactiveFormsModule,
    DialogModule,
    ButtonModule,
    InputTextModule,
    FloatLabelModule,
    Password,
    FieldErrors,
    DialogHeaderComponent,
  ],
  templateUrl: './super-admin-form-dialog.html',
})
export class SuperAdminFormDialog {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly usersClient = inject(UsersClient);
  private readonly messageHelper = inject(ToastHelper);
  protected readonly t = injectT();

  visible = model.required<boolean>();
  saved = output<void>();

  readonly loading = signal(false);

  readonly form = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    firstName: ['', [Validators.required, Validators.maxLength(50)]],
    lastName: ['', [Validators.required, Validators.maxLength(50)]],
    password: [
      '',
      [
        Validators.required,
        Validators.minLength(6),
        Validators.pattern(/^(?=.*\d)(?=.*[a-z])(?=.*[A-Z])(?=.*[^a-zA-Z0-9]).{6,}$/),
      ],
    ],
  });

  onSubmit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.loading.set(true);
    const command: CreateSuperAdminCommand = this.form.getRawValue();

    this.usersClient
      .createSuperAdmin(command)
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success(this.t('platformUsers.createSuccess'));
          this.visible.set(false);
          this.form.reset();
          this.saved.emit();
        },
        error: () => {
          this.messageHelper.error(this.t('platformUsers.createError'));
        },
      });
  }
}
