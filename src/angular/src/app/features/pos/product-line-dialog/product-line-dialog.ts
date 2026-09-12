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
import { form, max, min } from '@angular/forms/signals';
import type { DisplayCurrency } from '@core/api/models';
import { MAX_MONEY_AMOUNT } from '@core/constants';
import { injectT } from '@core/i18n';
import { requiredWhenTouched, SIGNAL_FORM } from '@shared/forms';
import { SettlementPipe } from '@shared/money';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import type { DraftItem } from '../shared/sale-draft';
import { SellerLimits } from '../shared/seller-limits';

/**
 * Corrects the price of a barcoded piece already in the basket.
 *
 * <p><b>One field, and deliberately one.</b> A `Product` row is one physical piece: its quantity is
 * fixed at 1, `lineTotal` ignores it outright, and the backend validator skips the quantity rule for
 * a line carrying a `ProductId`. A quantity box here could only ever be a number that changes
 * nothing, which is worse than no box at all. What a jeweler actually negotiates over a scanned
 * piece is the price — indirim, yuvarlama — so that is the whole of this dialog.</p>
 *
 * <p>Adding is not a shape this has: barcoded stock arrives by scanner, straight into the basket,
 * because a dialog between the reader and the basket is two taps per piece with a customer waiting.
 * This is the way back to a row, not a second way in.</p>
 *
 * <p>Nothing is sent anywhere. The basket lives on the phone until "fişi tamamla", and the price
 * typed here rides out on that one call like every other line — which is also why the seller may
 * type any figure at all: the list price is a suggestion, the agreed price is the fiş.</p>
 */
@Component({
  selector: 'app-product-line-dialog',
  imports: [AppDialog, FloatLabel, InputNumber, SIGNAL_FORM, SettlementPipe],
  templateUrl: './product-line-dialog.html',
})
export class ProductLineDialog {
  /** Feeds p-inputnumber so number parsing follows the app locale, not the browser's. */
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();

  /** The row being corrected. Null only while the dialog has never been opened. */
  readonly editing = input<DraftItem | null>(null);

  /** The money the fiş is written in — what this price is quoted in. */
  readonly currency = input.required<DisplayCurrency>();

  readonly saved = output<DraftItem>();

  /** The piece's own name, so the header says which of five rows is being corrected. */
  protected readonly label = computed(() => this.editing()?.label ?? '');

  private readonly limits = inject(SellerLimits);

  /**
   * The least this piece may go for, or null when the person at the counter has no floor.
   *
   * <p>Measured against what was on the label, not against `price` — `price` is already whatever the
   * counter last settled on, and a floor that moved with it would let a line be walked down a step at
   * a time.</p>
   */
  protected readonly floor = computed(() => this.limits.floorUnder(this.editing()?.labelPrice));

  /**
   * The price the piece was scanned at, offered back — and only while the box disagrees with it.
   *
   * <p><b>The buying side has had this since it shipped and selling never did.</b> Under a hurda box
   * the shop's own figure prints and tapping it writes it in; over here a seller who typed a number
   * to see how it looked had no way home, and the piece had to be taken off the fiş and scanned
   * again. The figure was never missing — every scanned line carries `labelPrice`, which is what
   * {@link floor} is already measured against — it just had nowhere to be tapped.</p>
   *
   * <p>Null once the two agree, so the control is never a button that does nothing, and null for a
   * line that carries no label at all rather than offering a way back to nowhere.</p>
   */
  protected readonly labelPrice = computed(() => {
    const label = this.editing()?.labelPrice ?? null;

    return label === null || label === this.draft().price ? null : label;
  });

  /**
   * Writes the label back into the box.
   *
   * <p>Dirtied as well as set: the field has to count as touched or the form treats the restored
   * figure as one the seller never entered — the same pairing `ValuableLineFields.useStandard` makes
   * for the figure on the other side of the counter.</p>
   */
  protected useLabelPrice(price: number): void {
    this.priceForm.price().value.set(price);
    this.priceForm.price().markAsDirty();
  }

  private readonly draft = linkedSignal({
    source: () => ({ visible: this.visible(), editing: this.editing() }),
    computation: ({ editing }) => ({ price: (editing?.price ?? null) as number | null }),
  });

  protected readonly priceForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.price);
      // The shop's floor where there is one, and zero where there is not: a piece thrown in for free
      // is a real thing at a counter, and the backend's own item validator says so in as many words.
      // One validator for both because they are the same rule — the least this line may be — and two
      // would eventually disagree about which wins.
      min(path.price, () => this.floor() ?? 0);
      max(path.price, MAX_MONEY_AMOUNT);
    },
    {
      // No API call — this writes to the in-memory basket — but the action still belongs here:
      // `FormRoot` only runs the framework's `submit()`, which touches the whole tree before it
      // reads validity, when a submission action is configured. Without one an empty required box
      // never turns red. See the twin note in `ItemDialog`.
      submission: { action: async () => this.saveLine() },
    },
  );

  private saveLine(): undefined {
    const line = this.editing();
    const { price } = this.draft();
    if (line === null || price === null) return undefined;

    // A barcoded piece is one piece: its price and its line total are the same figure, so there is
    // no lot to price and `PriceBasis.Lot` would mean nothing here.
    this.saved.emit({ ...line, basis: 'PerUnit', price });
    this.visible.set(false);

    return undefined;
  }
}
