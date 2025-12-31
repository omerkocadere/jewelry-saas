import { Component, effect, inject, input, model, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { DialogModule } from 'primeng/dialog';
import { ButtonModule } from 'primeng/button';
import { InputNumberModule } from 'primeng/inputnumber';
import { MessageModule } from 'primeng/message';
import { CategoryDto, Client, UpdateTenantCategorySettingCommand } from '@core/api/api-client';
import { DialogHeaderComponent } from '@shared/ui';
import { MessageHelper } from '@core/services';
import { finalize } from 'rxjs';

@Component({
  selector: 'app-category-margin-edit-dialog',
  imports: [
    ReactiveFormsModule,
    DialogModule,
    ButtonModule,
    InputNumberModule,
    MessageModule,
    DialogHeaderComponent,
  ],
  templateUrl: './category-margin-edit-dialog.component.html',
})
export class CategoryMarginEditDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(Client);
  private readonly messageHelper = inject(MessageHelper);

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
    // Auto-populate form when initialMargin changes
    effect(() => {
      const isVisible = this.visible();
      const margin = this.initialMargin();

      if (isVisible) {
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
            `${category.name} kategorisi için kar marjı güncellendi.`,
            'Başarılı'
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
