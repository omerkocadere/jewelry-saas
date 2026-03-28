import { Component, computed, DestroyRef, inject, input, model, output, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  CategoryDto,
  PricingMode,
  TenantCategorySettingsClient,
  UpdateTenantCategorySettingCommand,
} from '@core/api/api-client';
import { ToastHelper } from '@core/services';
import { injectT } from '@core/i18n';
import { InputNumberLocaleDirective } from '@shared/directives/input-number-locale.directive';
import { DialogHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputNumberModule } from 'primeng/inputnumber';
import { MessageModule } from 'primeng/message';
import { SelectModule } from 'primeng/select';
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
    FloatLabelModule,
    SelectModule,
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
  initialPricingMode = input<PricingMode>('GramBased');
  loading = signal(false);
  saved = output<void>();

  readonly pricingModeOptions = computed<{ label: string; value: PricingMode }[]>(() => [
    { label: this.t('productForm.pricingModeGramBased'), value: 'GramBased' },
    { label: this.t('productForm.pricingModeFixedCost'), value: 'FixedCost' },
  ]);

  // ============ FORM ============
  editForm = this.fb.group({
    profitMargin: [null as number | null, [Validators.required, Validators.min(0)]],
    defaultPricingMode: ['GramBased' as PricingMode, [Validators.required]],
  });

  // ============ LIFECYCLE ============
  constructor() {
    // Sync form when EITHER visibility OR margin/mode changes
    combineLatest([
      toObservable(this.visible),
      toObservable(this.initialMargin),
      toObservable(this.initialPricingMode),
    ])
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(([visible, margin, pricingMode]) => {
        if (visible) {
          this.editForm.patchValue(
            { profitMargin: margin, defaultPricingMode: pricingMode },
            { emitEvent: false },
          );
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
      defaultPricingMode: this.editForm.value.defaultPricingMode!,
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
        error: () => {
          this.messageHelper.error(this.t('categorySettings.editError'));
        },
      });
  }

  onCancel() {
    this.visible.set(false);
    this.editForm.reset();
  }
}
