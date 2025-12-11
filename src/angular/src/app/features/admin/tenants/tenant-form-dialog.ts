import { CommonModule } from '@angular/common';
import { Component, effect, inject, input, model, output, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { TextareaModule } from 'primeng/textarea';
import { Client, TenantDto } from '../../../core/api/api-client';
import { MessageHelper } from '../../../core/services/message.helper';
import { ErrorStore } from '../../../core/ui';
import { FieldErrors } from '../../../shared/components/field-errors/field-errors';

@Component({
  selector: 'app-tenant-form-dialog',
  imports: [
    CommonModule,
    ReactiveFormsModule,
    DialogModule,
    ButtonModule,
    InputTextModule,
    FloatLabelModule,
    TextareaModule,
    MessageModule,
    FieldErrors,
  ],
  templateUrl: './tenant-form-dialog.html',
})
export class TenantFormDialog {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly api = inject(Client);
  private readonly messageHelper = inject(MessageHelper);
  readonly errorStore = inject(ErrorStore);

  visible = model.required<boolean>();
  tenant = input<TenantDto | null>(null);
  saved = output<void>();

  readonly loading = signal(false);
  readonly isEditMode = signal(false);
  readonly dialogTitle = signal('Yeni Kiracı Oluştur');

  readonly tenantForm = this.fb.group({
    name: ['Trial Tenant', [Validators.required, Validators.maxLength(200)]],
    description: ['', [Validators.maxLength(1000)]],
    contactEmail: ['', [Validators.email, Validators.maxLength(255)]],
    contactPhone: ['', [Validators.maxLength(50)]],
  });

  constructor() {
    effect(() => {
      const tenantData = this.tenant();

      if (tenantData) {
        this.isEditMode.set(true);
        this.dialogTitle.set('Kiracıyı Düzenle');
        this.tenantForm.patchValue(tenantData);
      } else {
        this.isEditMode.set(false);
        this.dialogTitle.set('Yeni Kiracı Oluştur');
        this.tenantForm.reset();
      }

      this.loading() ? this.tenantForm.disable() : this.tenantForm.enable();
      this.errorStore.clearErrors();
    });
  }

  onSubmit(): void {
    this.tenantForm.markAllAsTouched();

    if (this.tenantForm.invalid) {
      return;
    }

    this.loading.set(true);
    this.errorStore.clearErrors();

    const formValue = this.tenantForm.value;
    const command = {
      name: formValue.name!,
      description: formValue.description || undefined,
      contactEmail: formValue.contactEmail || undefined,
      contactPhone: formValue.contactPhone || undefined,
    };

    const successMessage = this.isEditMode()
      ? 'Kiracı başarıyla güncellendi'
      : 'Kiracı başarıyla oluşturuldu';

    const handleSuccess = () => {
      this.messageHelper.success(successMessage);
      this.visible.set(false);
      this.saved.emit();
    };

    const handleComplete = () => {
      this.loading.set(false);
    };

    if (this.isEditMode()) {
      this.api
        .updateTenant(this.tenant()!.id, { ...command })
        .subscribe({ next: handleSuccess, complete: handleComplete });
    } else {
      this.api.createTenant(command).subscribe({ next: handleSuccess, complete: handleComplete });
    }
  }

  onCancel(): void {
    this.visible.set(false);
  }
}
