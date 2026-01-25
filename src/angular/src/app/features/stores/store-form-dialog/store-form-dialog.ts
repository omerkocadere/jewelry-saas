import { CommonModule } from '@angular/common';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  model,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  Client,
  CreateStoreCommand,
  StoreDto,
  UpdateStoreCommand,
  UsageInfoDto,
} from '@core/api/api-client';
import { MessageHelper } from '@core/services';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { DialogHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CheckboxModule } from 'primeng/checkbox';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputTextModule } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { TextareaModule } from 'primeng/textarea';
import { distinctUntilChanged, finalize } from 'rxjs';

@Component({
  selector: 'app-store-form-dialog',
  imports: [
    CommonModule,
    ReactiveFormsModule,
    DialogModule,
    DialogHeaderComponent,
    ButtonModule,
    FloatLabelModule,
    InputTextModule,
    TextareaModule,
    CheckboxModule,
    UsageIndicator,
    Message,
    FieldErrors,
  ],
  templateUrl: './store-form-dialog.html',
})
export class StoreFormDialog {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly api = inject(Client);
  private readonly messageHelper = inject(MessageHelper);
  private readonly destroyRef = inject(DestroyRef);

  // Inputs/Outputs
  visible = model.required<boolean>();
  store = input<StoreDto | null>(null);
  usage = input<UsageInfoDto | null>(null);
  saved = output<void>();

  // State
  readonly loading = signal(false);

  // Computed
  readonly isEditMode = computed(() => this.store() !== null);
  readonly dialogTitle = computed(() =>
    this.isEditMode() ? 'Mağazayı Düzenle' : 'Yeni Mağaza Oluştur',
  );

  readonly submitEnabled = computed(() => {
    if (this.isEditMode()) return true; // Edit mode always allowed
    const usageData = this.usage();
    if (!usageData) return true; // Loading state - allow
    if (usageData.limits.maxStores === -1) return true; // Unlimited
    return usageData.storeCount < usageData.limits.maxStores;
  });

  readonly saveDisabled = computed(() => this.loading() || !this.submitEnabled());

  // Form
  readonly storeForm = this.fb.group({
    name: ['', [Validators.required, Validators.maxLength(200)]],
    description: ['', [Validators.maxLength(1000)]],
  });

  constructor() {
    // Sync store data to form (signal → form)
    toObservable(this.store)
      .pipe(distinctUntilChanged(), takeUntilDestroyed(this.destroyRef))
      .subscribe((store) => {
        if (store) {
          this.populateForm(store);
        } else {
          this.resetForm();
        }
      });
  }

  private populateForm(store: StoreDto): void {
    this.storeForm.patchValue({
      name: store.name,
      description: store.description ?? '',
    });
  }

  private resetForm(): void {
    this.storeForm.reset();
  }

  onSubmit(): void {
    if (this.storeForm.invalid) {
      this.storeForm.markAllAsTouched();
      return;
    }

    this.loading.set(true);
    const formValue = this.storeForm.getRawValue();

    const successMessage = this.isEditMode()
      ? 'Mağaza başarıyla güncellendi'
      : 'Mağaza başarıyla oluşturuldu';

    const handleSuccess = () => {
      this.messageHelper.success(successMessage);
      this.visible.set(false);
      this.saved.emit();
    };

    if (this.isEditMode()) {
      const storeId = this.store()!.id;
      const command: UpdateStoreCommand = {
        id: storeId,
        name: formValue.name,
        description: formValue.description || undefined,
      };

      this.api
        .updateStore(storeId, command)
        .pipe(finalize(() => this.loading.set(false)))
        .subscribe({ next: handleSuccess });
    } else {
      const command: CreateStoreCommand = {
        name: formValue.name,
        description: formValue.description || undefined,
      };

      this.api
        .createStore(command)
        .pipe(finalize(() => this.loading.set(false)))
        .subscribe({ next: handleSuccess });
    }
  }
}
