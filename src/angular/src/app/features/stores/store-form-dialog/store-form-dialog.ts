import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { form, maxLength } from '@angular/forms/signals';
import type { CreateStoreCommand, StoreDto, UpdateStoreCommand } from '@core/api/models';
import { StoresService } from '@core/api/stores/stores.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Textarea } from 'primeng/textarea';

@Component({
  selector: 'app-store-form-dialog',
  imports: [AppDialog, FloatLabel, InputText, Textarea, SIGNAL_FORM],
  templateUrl: './store-form-dialog.html',
})
export class StoreFormDialog {
  private readonly api = inject(StoresService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /** The row being edited, or `null` to create one. */
  readonly store = input<StoreDto | null>(null);
  readonly saved = output<void>();

  protected readonly isEditMode = computed(() => this.store() !== null);
  protected readonly dialogTitle = computed(() =>
    this.isEditMode() ? this.t('storeForm.editTitle') : this.t('storeForm.createTitle'),
  );

  /**
   * Seeded from the row every time the dialog opens, and again if the row changes under it.
   *
   * `linkedSignal` and not the `toObservable(store).subscribe(…)` that used to sit in the
   * constructor: that pushed into the form from outside the reactive graph, needed a `DestroyRef`
   * to tear down, and left `touched` behind on close — which `ResetOnDialogClose` now handles.
   */
  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({
      name: this.store()?.name ?? '',
      description: this.store()?.description ?? '',
    }),
  });

  protected readonly storeForm = form(
    this.draft,
    (path) => {
      // Mirrors Create/UpdateStoreCommandValidator: NotEmpty + MaximumLength(200) on the name,
      // MaximumLength(1000) on the description, which is optional there and here.
      requiredWhenTouched(path.name);
      maxLength(path.name, 200);
      maxLength(path.description, 1000);
    },
    {
      submission: {
        action: async (field) => {
          const { name, description } = this.draft();
          const existing = this.store();
          // An emptied textarea clears the column rather than storing "".
          const payload = { name, description: description || null };

          const failure = await submitToApi(field, (o) =>
            existing
              ? this.api.updateStore(
                  existing.id,
                  { id: existing.id, ...payload } satisfies UpdateStoreCommand,
                  o,
                )
              : this.api.createStore(payload satisfies CreateStoreCommand, o),
          );
          if (failure) return failure;

          this.toast.success(
            this.t(existing ? 'storeForm.updateSuccess' : 'storeForm.createSuccess'),
          );
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
