import { Component, DestroyRef, inject, input, model, output, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  CategoryDto,
  TenantCategorySettingsClient,
  UpdateTenantCategorySettingCommand,
} from '@core/api/api-client';
import { ToastHelper } from '@core/services';
import { injectT } from '@core/i18n';
import { InputNumberLocaleDirective } from '@shared/directives/input-number-locale.directive';
import { DialogHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { InputNumberModule } from 'primeng/inputnumber';
import { MessageModule } from 'primeng/message';
import { combineLatest, finalize } from 'rxjs';

@Component({
  selector: 'app-category-margin-edit-dialog',
  imports: [
    ReactiveFormsModule,
    DialogModule,
    ButtonModule,
    InputNumberModule,
    InputNumberLocaleDirective,
    MessageModule,
    DialogHeaderComponent,
  ],
  templateUrl: './category-margin-edit-dialog.html',
})
export class CategoryMarginEditDialog {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(TenantCategorySettingsClient);
  private readonly messageHelper = inject(ToastHelper);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();

  visible = model.required<boolean>();
  category = input<CategoryDto | null>(null);
  initialMargin = input.required<number>();
  loading = signal(false);
  saved = output<void>();

  // ============ FORM ============
  editForm = this.fb.group({
    profitMargin: [null as number | null, [Validators.required, Validators.min(0)]],
  });

  // ============ LIFECYCLE ============
  constructor() {
    // Sync form when EITHER visibility OR margin changes
    // combineLatest makes the intent explicit: both signals matter
    combineLatest([toObservable(this.visible), toObservable(this.initialMargin)])
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(([visible, margin]) => {
        if (visible) {
          this.editForm.patchValue({ profitMargin: margin }, { emitEvent: false });
        }
      });
  }

  // ============ ACTIONS ============
  onSave() {
    if (this.editForm.invalid) {
      this.editForm.markAllAsTouched();
      return;
    }

    const category = this.category();
    if (!category) return;

    this.loading.set(true);

    const command: UpdateTenantCategorySettingCommand = {
      categoryId: category.id,
      profitMargin: this.editForm.value.profitMargin!,
    };

    this.api
      .updateTenantCategorySetting(command)
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success(
            this.t('categorySettings.editSuccessMessage', { name: category.name }),
            this.t('categorySettings.editSuccessTitle'),
          );
          this.visible.set(false);
          this.saved.emit();
        },
      });
  }

  onCancel() {
    this.visible.set(false);
    this.editForm.reset();
  }
}
