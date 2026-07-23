import { Component, computed, inject, input, model, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TenantDto, TenantsClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { DialogHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputMask } from 'primeng/inputmask';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { finalize } from 'rxjs';

@Component({
  selector: 'app-tenant-form-dialog',
  imports: [
    ReactiveFormsModule,
    DialogModule,
    ButtonModule,
    InputTextModule,
    InputMask,
    FloatLabelModule,
    TextareaModule,
    FieldErrors,
    DialogHeader,
  ],
  templateUrl: './tenant-form-dialog.html',
})
export class TenantFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(TenantsClient);
  private readonly messageHelper = inject(ToastHelper);
  protected readonly t = injectT();

  visible = model.required<boolean>();
  tenant = input.required<TenantDto>();
  saved = output<void>();

  readonly loading = signal(false);
  readonly dialogTitle = computed(() => this.t('tenantList.formTitle'));

  readonly tenantForm = this.fb.group({
    name: [null as string | null, [Validators.required, Validators.maxLength(200)]],
    description: [null as string | null, [Validators.maxLength(1000)]],
    contactEmail: [null as string | null, [Validators.email, Validators.maxLength(255)]],
    contactPhone: [null as string | null, [Validators.maxLength(50)]],
  });

  // Repatch the form from the source tenant each time the dialog opens (bound to PrimeNG's onShow),
  // so edits abandoned on a previous close (Cancel, X, ESC, or mask) never linger — including a
  // same-tenant reopen. Reacting to the dialog's own open event is the right tool; an effect for
  // form synchronization is discouraged by the Angular reactivity guidelines.
  protected syncFormFromTenant(): void {
    const tenant = this.tenant();
    this.tenantForm.reset({
      name: tenant.name,
      description: tenant.description,
      contactEmail: tenant.contactEmail,
      contactPhone: tenant.contactPhone,
    });
  }

  onSubmit(): void {
    if (this.tenantForm.invalid) {
      this.tenantForm.markAllAsTouched();
      return;
    }

    this.loading.set(true);
    const formValue = this.tenantForm.getRawValue();

    this.api
      .updateTenant(this.tenant().id, {
        id: this.tenant().id,
        name: formValue.name!,
        description: formValue.description || null,
        contactEmail: formValue.contactEmail || null,
        contactPhone: formValue.contactPhone || null,
      })
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success(this.t('tenantList.formUpdateSuccess'));
          this.visible.set(false);
          this.saved.emit();
        },
      });
  }

  onCancel(): void {
    this.visible.set(false);
  }
}
