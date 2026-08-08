import { Component, inject, input, LOCALE_ID, linkedSignal, model, output } from '@angular/core';
import { form, max, min } from '@angular/forms/signals';
import type { DisplayCurrency, MarkAsSoldCommand } from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { MAX_MONEY_AMOUNT } from '@core/constants';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { AppDialog } from '@shared/ui';
import { CURRENCY_OPTIONS } from '@shared/constants/currency.constants';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { SelectButton } from 'primeng/selectbutton';


@Component({
  selector: 'app-mark-as-sold-dialog',
  templateUrl: './mark-as-sold-dialog.html',
  imports: [AppDialog, ButtonDirective, InputNumber, SelectButton, FloatLabel, SIGNAL_FORM],
})
export class MarkAsSoldDialog {
  /** Feeds p-inputnumber so number parsing follows the app locale, not the browser's. */
  protected readonly locale = inject(LOCALE_ID);

  readonly visible = model<boolean>(false);
  readonly productId = input.required<number>();
  readonly defaultPrice = input<number>(0);
  readonly defaultCurrency = input<DisplayCurrency>('TRY');
  readonly saved = output<void>();

  private readonly products = inject(ProductsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  protected readonly currencyOptions = CURRENCY_OPTIONS;

  /**
   * Re-seeded whenever the dialog opens — and whenever `defaultCurrency` changes, because a
   * `linkedSignal`'s `computation` runs inside the reactive context, so what it reads is a
   * dependency too, not just `source`.
   *
   * `linkedSignal` and not an `effect` that writes the form: Angular asks outright to *"avoid using
   * effects for propagation of state changes"* and names this as the shape to use instead.
   *
   * The price starts empty on purpose. The list price is a suggestion, and `fillDefaultPrice` is
   * how the user accepts it.
   */
  private readonly sale = linkedSignal({
    source: this.visible,
    computation: () => ({
      salePrice: null as number | null,
      currencyCode: this.defaultCurrency(),
    }),
  });

  protected readonly saleForm = form(
    this.sale,
    (path) => {
      // Bounds mirror `MarkAsSoldCommandValidator`: `GreaterThan(0)` and `LessThanOrEqualTo(…)`.
      // The floor is 0.01 rather than a bare "> 0" because the input carries `maxFractionDigits=2`,
      // which makes one kuruş the smallest amount it can produce.
      requiredWhenTouched(path.salePrice);
      min(path.salePrice, 0.01);
      max(path.salePrice, MAX_MONEY_AMOUNT);

      // No rule on the currency: it is seeded from the product and its `p-selectbutton` is
      // `[allowEmpty]="false"`, so it cannot be cleared and a `required` here could never fire.
    },
    {
      submission: {
        action: async (field) => {
          const id = this.productId();
          const { salePrice, currencyCode } = this.sale();

          // Non-null by validation — `submit()` touches the tree before it reads validity.
          const command: MarkAsSoldCommand = { id, salePrice: salePrice!, currencyCode };

          const failure = await submitToApi(field, (o) => this.products.markAsSold(id, command, o));
          if (failure) return failure;

          this.toast.success(this.t('productDetail.markAsSoldSuccess'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );

  /**
   * Accepts the calculated list price as the agreed one — currency included. That price is quoted
   * in `defaultCurrency`, so copying the amount without it would stamp, say, a lira figure as
   * dollars for anyone who had switched the toggle first.
   */
  protected fillDefaultPrice(): void {
    this.sale.set({ salePrice: this.defaultPrice(), currencyCode: this.defaultCurrency() });
  }
}
