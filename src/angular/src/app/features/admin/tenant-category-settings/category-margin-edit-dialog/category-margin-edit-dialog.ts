import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  model,
  output,
} from '@angular/core';
import { form } from '@angular/forms/signals';
import type {
  CategoryDto,
  PricingMode,
  UpdateTenantCategorySettingCommand,
} from '@core/api/models';
import { TenantCategorySettingsService } from '@core/api/tenant-category-settings/tenant-category-settings.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, atLeast, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { getPricingModeOptions } from '@shared/utils/product-helpers';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';

@Component({
  selector: 'app-category-margin-edit-dialog',
  imports: [AppDialog, InputNumber, Message, Select, SIGNAL_FORM],
  templateUrl: './category-margin-edit-dialog.html',
})
export class CategoryMarginEditDialog {
  /** Feeds p-inputnumber so number parsing follows the app locale, not the browser's. */
  protected readonly locale = inject(LOCALE_ID);

  private readonly api = inject(TenantCategorySettingsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly category = input.required<CategoryDto>();
  /** The tenant's override for this category, or 0 where it has never set one — `CategoryDto`
   *  carries no margin of its own, so there is no inherited value to fall back to. */
  readonly initialMargin = input.required<number>();
  readonly initialPricingMode = input<PricingMode>('GramBased');
  readonly saved = output<void>();

  protected readonly pricingModeOptions = computed(() => getPricingModeOptions(this.t));

  /**
   * Seeded from the row every time the dialog opens, and again if the row's values change under it.
   *
   * `linkedSignal` and not an `effect` that patches the form: Angular asks outright to *"avoid
   * using effects for propagation of state changes"*. The inputs read here are dependencies just
   * like `source`, because a `linkedSignal`'s `computation` runs inside the reactive context.
   */
  private readonly setting = linkedSignal({
    source: this.visible,
    computation: () => ({
      profitMargin: this.initialMargin() as number | null,
      defaultPricingMode: this.initialPricingMode(),
    }),
  });

  protected readonly editForm = form(
    this.setting,
    (path) => {
      // Mirrors `UpdateTenantCategorySettingCommandValidator`: `GreaterThanOrEqualTo(0)`. No ceiling
      // there, so none here — a margin above 100% is a real, if unusual, thing to charge.
      //
      // `atLeast`, not `min`: a bound on a number box is the form's to refuse by, never the box's
      // to move a figure to. Nothing can be typed under this one — the box's own `[min]="0"` keeps
      // the minus sign out — so it only ever catches a margin that did not come from the box.
      requiredWhenTouched(path.profitMargin);
      atLeast(path.profitMargin, 0);

      // No rule on the pricing mode: it is seeded from the row and `p-select` has no clear button
      // here, so it cannot be emptied and a `required` could never fire.
    },
    {
      submission: {
        action: async (field) => {
          const category = this.category();
          const { profitMargin, defaultPricingMode } = this.setting();

          const command: UpdateTenantCategorySettingCommand = {
            categoryId: category.id,
            // Non-null by validation — `submit()` touches the tree before it reads validity.
            profitMargin: profitMargin!,
            defaultPricingMode,
          };

          const failure = await submitToApi(field, (o) =>
            this.api.updateTenantCategorySetting(command, o),
          );
          if (failure) return failure;

          this.toast.success(
            this.t('categorySettings.editSuccessMessage', { name: category.name }),
            this.t('categorySettings.editSuccessTitle'),
          );
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
