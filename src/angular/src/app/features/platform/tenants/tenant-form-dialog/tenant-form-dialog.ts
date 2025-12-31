import { Component, computed, effect, inject, input, model, output, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputMask } from 'primeng/inputmask';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { TextareaModule } from 'primeng/textarea';
import { finalize } from 'rxjs';
import { Client, TenantDto } from '../../../../core/api/api-client';
import { MessageHelper } from '../../../../core/services/message.helper';
import { ErrorStore } from '../../../../core/ui';
import { FieldErrors } from '../../../../shared/components/field-errors/field-errors';
import { DialogHeaderComponent } from '../../../../shared/ui';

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
    MessageModule,
    FieldErrors,
    DialogHeaderComponent,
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
  readonly isEditMode = computed(() => !!this.tenant());
  readonly dialogTitle = computed(() =>
    this.isEditMode() ? 'Kiracıyı Düzenle' : 'Yeni Kiracı Oluştur'
  );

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
        this.tenantForm.patchValue(tenantData);
      } else {
        this.tenantForm.reset();
      }

      this.errorStore.clearErrors();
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
        .updateTenant(this.tenant()!.id, formValue)
        .pipe(finalize(handleComplete))
        .subscribe({ next: handleSuccess });
    } else {
      this.api
        .createTenant(formValue)
        .pipe(finalize(handleComplete))
        .subscribe({ next: handleSuccess });
    }
  }

  onCancel(): void {
    this.visible.set(false);
  }
}
