import { Component, effect, inject, input, model, output } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { DialogModule } from 'primeng/dialog';
import { ButtonModule } from 'primeng/button';
import { InputNumberModule } from 'primeng/inputnumber';
import { MessageModule } from 'primeng/message';
import { CategoryDto } from '@core/api/api-client';
import { DialogHeaderComponent } from '@shared/ui';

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

  visible = model.required<boolean>();
  category = input<CategoryDto | null>(null);
  initialMargin = input.required<number>();
  loading = input<boolean>(false);
  save = output<number>();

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

    const margin = this.editForm.value.profitMargin!;
    this.save.emit(margin);
  }

  onCancel() {
    this.visible.set(false);
    this.editForm.reset();
  }
}
