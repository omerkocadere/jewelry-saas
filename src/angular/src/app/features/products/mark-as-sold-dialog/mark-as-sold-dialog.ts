import {
  Component,
  computed,
  inject,
  input,
  LOCALE_ID,
  linkedSignal,
  model,
  output,
  signal,
} from '@angular/core';
import { form, max, min, type FieldTree, type TreeValidationResult } from '@angular/forms/signals';
import type { DisplayCurrency, MarkAsSoldCommand } from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { MAX_MONEY_AMOUNT } from '@core/constants';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { AppDialog } from '@shared/ui';
import { CURRENCY_OPTIONS } from '@shared/money';
import { BelowCostDialog, belowCostLosses, type BelowCostLine } from '@shared/pricing';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { SelectButton } from 'primeng/selectbutton';

/**
 * What the dialog is agreeing: a price and the money it is in.
 *
 * Named rather than inferred because {@link MarkAsSoldDialog.send} takes the field tree as a
 * parameter — the plain submit and the resend after a loss is agreed to are the same write — and a
 * `typeof this.saleForm` there is a type that refers to its own initializer.
 */
interface AgreedSale {
  salePrice: number | null;
  currencyCode: DisplayCurrency;
}

@Component({
  selector: 'app-mark-as-sold-dialog',
  templateUrl: './mark-as-sold-dialog.html',
  imports: [
    AppDialog,
    BelowCostDialog,
    ButtonDirective,
    InputNumber,
    SelectButton,
    FloatLabel,
    SIGNAL_FORM,
  ],
})
export class MarkAsSoldDialog {
  /** Feeds p-inputnumber so number parsing follows the app locale, not the browser's. */
  protected readonly locale = inject(LOCALE_ID);

  readonly visible = model<boolean>(false);
  readonly productId = input.required<number>();
  readonly defaultPrice = input<number>(0);
  readonly defaultCurrency = input<DisplayCurrency>('TRY');
  /** How the piece is named on the loss card — the screen's own label, as at the counter. */
  readonly productLabel = input<string>('');
  readonly saved = output<void>();
  /**
   * The seller wants the full sale instead — a fiş, a drawer movement, a customer, a trade-in. This
   * dialog cannot write any of that (`MarkAsSoldCommand` records no document), so it hands the piece
   * to the till and lets the parent do the navigating.
   */
  readonly sellAtTill = output<void>();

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
  private readonly sale = linkedSignal<boolean, AgreedSale>({
    source: this.visible,
    computation: () => ({
      salePrice: null,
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
        action: (field) => this.send(field),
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

  // ── Selling under cost ───────────────────────────────────────────────
  /**
   * The loss the server reported, or null while there is nothing to ask.
   *
   * <p><b>This screen used to ask nothing at all.</b> `MarkAsSoldCommand` applied no price policy:
   * no cost check, no seller floor, no question — and the endpoint is `AnyTenantRole`, so a seller
   * refused a lira under their floor at the till could sell the same piece here for one lira. The
   * backend now judges it through `ProductPriceGuard`, exactly as the till does, and this is the
   * owner's half of the answer.</p>
   */
  protected readonly belowCost = signal<BelowCostLine[] | null>(null);
  protected readonly belowCostVisible = computed(() => this.belowCost() !== null);

  /** The money the figures on the loss card are denominated in — whatever this sale was priced in. */
  protected readonly soldCurrency = computed(() => this.sale().currencyCode);

  /** True while the resend is in flight — the dialog locks all four of its exits on it. */
  private readonly resending = signal(false);

  protected onBelowCostVisible(visible: boolean): void {
    if (!visible) this.belowCost.set(null);
  }

  /** The owner means it: the same price again, with the loss agreed to. */
  protected acceptLoss(): void {
    void this.send(this.saleForm, true);
  }

  /**
   * One write, sent twice at most: plainly, then again with the loss agreed to.
   *
   * <p>Returns the form's own failure shape, so the plain send stays a submit action and the resend
   * can reuse it. The below-cost refusal reaches this screen through `onUnhandled` — `submitToApi`
   * maps field messages onto the form and hands everything else back to the caller, which is exactly
   * what a refusal the screen answers with a dialog is.</p>
   */
  private async send(field: FieldTree<AgreedSale>, acceptLoss = false): Promise<TreeValidationResult> {
    const id = this.productId();
    const { salePrice, currencyCode } = this.sale();

    // Non-null by validation — `submit()` touches the tree before it reads validity.
    const command: MarkAsSoldCommand = { id, salePrice: salePrice!, currencyCode, acceptLoss };

    if (acceptLoss) this.resending.set(true);

    let losses: BelowCostLine[] | null = null;
    const failure = await submitToApi(
      field,
      (o) => this.products.markAsSold(id, command, o),
      (error) => {
        const reported = belowCostLosses(error);
        if (reported && !acceptLoss) {
          losses = reported.map((loss) => ({ ...loss, label: this.productLabel() }));
        }
      },
    );

    this.resending.set(false);
    this.belowCost.set(losses);

    if (failure) return failure;

    this.belowCost.set(null);
    this.toast.success(this.t('productDetail.markAsSoldSuccess'));
    this.visible.set(false);
    this.saved.emit();
    return undefined;
  }

  /** Locked while either send is in flight, so the owner cannot agree to the same loss twice. */
  protected readonly busy = computed(() => this.saleForm().submitting() || this.resending());
}
