import { Component, DestroyRef, inject, input, model, output, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Client, TenantDto } from '@core/api/api-client';
import { MessageHelper } from '@core/services';
import { ErrorStore } from '@core/ui';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { DialogHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputMask } from 'primeng/inputmask';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { distinctUntilChanged, finalize } from 'rxjs';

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
    DialogHeaderComponent,
  ],
  templateUrl: './tenant-form-dialog.html',
})
export class TenantFormDialog {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(Client);
  private readonly messageHelper = inject(MessageHelper);
  private readonly destroyRef = inject(DestroyRef);
  readonly errorStore = inject(ErrorStore);

  visible = model.required<boolean>();
  tenant = input.required<TenantDto>();
  saved = output<void>();

  readonly loading = signal(false);
  readonly dialogTitle = 'Kiracıyı Düzenle';

  readonly tenantForm = this.fb.group({
    name: [null as string | null, [Validators.required, Validators.maxLength(200)]],
    description: [null as string | null, [Validators.maxLength(1000)]],
    contactEmail: [null as string | null, [Validators.email, Validators.maxLength(255)]],
    contactPhone: [null as string | null, [Validators.maxLength(50)]],
  });

  constructor() {
    // Sync tenant data to form (signal → form)
    toObservable(this.tenant)
      .pipe(
        distinctUntilChanged((prev, curr) => prev?.id === curr?.id),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((tenantData) => {
        if (tenantData) {
          this.tenantForm.patchValue({
            name: tenantData.name,
            description: tenantData.description,
            contactEmail: tenantData.contactEmail,
            contactPhone: tenantData.contactPhone,
          });
        }
      });
  }

  onSubmit(): void {
    if (this.tenantForm.invalid) {
      this.tenantForm.markAllAsTouched();
      return;
    }

    this.loading.set(true);
    this.errorStore.clearErrors();
    const formValue = this.tenantForm.getRawValue();

    this.api
      .updateTenant(this.tenant().id, {
        id: this.tenant().id,
        name: formValue.name!,
        description: formValue.description || undefined,
        contactEmail: formValue.contactEmail || undefined,
        contactPhone: formValue.contactPhone || undefined,
      })
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success('Kiracı başarıyla güncellendi');
          this.visible.set(false);
          this.saved.emit();
        },
      });
  }

  onCancel(): void {
    this.visible.set(false);
  }
}
