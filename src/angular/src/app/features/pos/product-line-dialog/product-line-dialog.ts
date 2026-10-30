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
import type { DisplayCurrency } from '@core/api/models';
import { MAX_MONEY_AMOUNT } from '@core/constants';
import { injectT } from '@core/i18n';
import { atLeast, atMost, requiredWhenTouched, SIGNAL_FORM } from '@shared/forms';
import { SettlementPipe } from '@shared/money';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { pricedByHand, type DraftItem, type ScannedPiece } from '../shared/sale-draft';
import { SellerLimits } from '../shared/seller-limits';

/**
 * The least a piece with no label may be priced at: one kuruş, the smallest figure the box can hold
 * (`maxFractionDigits=2`). See `ProductLineDialog.least`.
 */
const LEAST_UNLABELLED_PRICE = 0.01;

/**
 * The price of a barcoded piece, typed at the counter: a row already in the basket being corrected,
 * or a scanned piece nothing could price being given its first one.
 *
 * <p><b>One field, and deliberately one.</b> A `Product` row is one physical piece: its quantity is
 * fixed at 1, `lineTotal` ignores it outright, and the backend validator skips the quantity rule for
 * a line carrying a `ProductId`. A quantity box here could only ever be a number that changes
 * nothing, which is worse than no box at all. What a jeweler actually negotiates over a scanned
 * piece is the price — indirim, yuvarlama — so that is the whole of this dialog.</p>
 *
 * <p><b>Not how a piece is added, with one exception.</b> Barcoded stock arrives by scanner,
 * straight into the basket, because a dialog between the reader and the basket is two taps per piece
 * with a customer waiting. The exception is a piece the server could not price — the rate it needs
 * is not on the basket's lock, a feed outage. It used to go in at ₺0,00; now it stops here
 * ({@link unpriced}) and goes in at the figure the seller types, or not at all.</p>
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

  /** The row being corrected, or null while there is none. */
  readonly editing = input<DraftItem | null>(null);

  /**
   * A scanned piece nothing could price, waiting for its first price — or null. Never together with
   * {@link editing}: the piece is not in the basket yet.
   *
   * <p>The box opens empty, with no label to go back to and no floor to read: the server had no
   * figure for the piece, and one made up here would be a price sold by a tap.</p>
   */
  readonly unpriced = input<ScannedPiece | null>(null);

  /** The money the fiş is written in — what this price is quoted in. */
  readonly currency = input.required<DisplayCurrency>();

  /** The finished line: the row with its corrected price, or the piece priced by hand. */
  readonly saved = output<DraftItem>();

  /** Drives the dialog's own wording: a row being corrected is not a piece being added. */
  protected readonly isEditing = computed(() => this.editing() !== null);

  /** The piece's own name, so the header says which of five rows this is. */
  protected readonly label = computed(() => (this.editing() ?? this.unpriced())?.label ?? '');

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
   * The least the box takes: the seller's floor where there is one, and otherwise nothing — or, for
   * a piece that carries no label, a kuruş.
   *
   * <p><b>A labelled piece may be given away.</b> A piece thrown in for free is a real thing at a
   * counter, and the backend's own item validator says so in as many words. The tenant priced it; an
   * owner typing zero chose zero.</p>
   *
   * <p><b>A piece with no label may not.</b> Nothing priced it — it is being priced by hand for the
   * first time, or a rate renewal could not read it — so no floor stands under it here or on the
   * server, and a zero in the box is exactly the ₺0,00 line this dialog exists to stop.</p>
   */
  private readonly least = computed(() => {
    const floor = this.floor();
    if (floor !== null) return floor;

    return this.editing()?.labelPrice == null ? LEAST_UNLABELLED_PRICE : 0;
  });

  /**
   * The price the piece was scanned at, offered back — and only while the box disagrees with it.
   *
   * <p><b>The buying side has had this since it shipped and selling never did.</b> Under a hurda box
   * the tenant's own figure prints and tapping it writes it in; over here a seller who typed a number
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
    source: () => ({ visible: this.visible(), editing: this.editing(), unpriced: this.unpriced() }),
    computation: ({ editing }) => ({ price: (editing?.price ?? null) as number | null }),
  });

  protected readonly priceForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.price);
      // One validator for every lower bound — the seller's floor, zero, or a kuruş — because they
      // are the same rule, the least this line may be, and two would eventually disagree about
      // which wins. See `least`.
      //
      // `atLeast`, not `min`: `min` also hands the bound to the box, which turns a figure typed
      // under it into the bound as focus leaves — 0 became ₺0,01 and a figure under the floor
      // became the floor, each saved by the same tap. A figure under the least is refused, and
      // stays in the box as it was typed.
      atLeast(path.price, () => this.least());
      // `atMost`, not `max`, for the same reason from the other end: a price with a digit too
      // many became the ceiling and was saved.
      atMost(path.price, MAX_MONEY_AMOUNT);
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
    const { price } = this.draft();
    if (price === null) return undefined;

    const line = this.pricedAt(price);
    if (line === null) return undefined;

    this.saved.emit(line);
    this.visible.set(false);

    return undefined;
  }

  /** The line the dialog leaves with at `price`, or null while it was opened on nothing. */
  private pricedAt(price: number): DraftItem | null {
    const editing = this.editing();

    // A barcoded piece is one piece: its price and its line total are the same figure, so there is
    // no lot to price and `PriceBasis.Lot` would mean nothing here.
    if (editing !== null) return { ...editing, basis: 'PerUnit', price };

    const unpriced = this.unpriced();

    return unpriced === null ? null : pricedByHand(unpriced, price);
  }
}
