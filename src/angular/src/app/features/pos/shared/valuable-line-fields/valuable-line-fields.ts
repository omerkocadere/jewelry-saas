import { Component, computed, inject, input, linkedSignal, LOCALE_ID } from '@angular/core';
import type { Field } from '@angular/forms/signals';
import type { DisplayCurrency, SettlementUnit, ValuableKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FormsModule } from '@angular/forms';
import { SIGNAL_FORM } from '@shared/forms';
import { isMetalUnit, SettlementPipe } from '@shared/money';
import { isCountedInPieces, needsCurrency, quantityDigits } from '@shared/valuables/valuable';
import { lineTotalOf, round } from '../sale-draft';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import type { InputNumberMode } from 'primeng/types/inputnumber';

/**
 * How much, and at what price — the two numbers every POS line comes down to.
 *
 * <p>Both dialogs asked for them with their own copy of this markup, so the same fix had to be made
 * twice on the same afternoon and the unit they count in could drift apart. What the quantity is
 * called ("gram", "adet", "$") and how many decimals it takes both follow from the kind, and that
 * rule has one home.</p>
 *
 * <p><b>Every box here says what it is denominated in.</b> The price is the document's money and the
 * quantity of a cash line is the banknote's, and the two are routinely different — 100 $ at 41,20 ₺.
 * Both used to render as bare decimals with the quantity labelled "Tutar", which is the word for
 * "amount" and not the name of any currency, so the seller was typing two numbers into two identical
 * boxes and holding the difference in their head. `mode="currency"` is what PrimeNG's InputNumber
 * offers for exactly this, and it places the symbol where each locale puts it.</p>
 *
 * <p><b>The price disappears for money in the document's own currency.</b> A lira against a lira has
 * no rate, so a field that could only ever read 1,00 is one more thing to read and one more thing to
 * mistype — and the amount takes the whole row instead of sitting in half of one.</p>
 */
@Component({
  selector: 'app-valuable-line-fields',
  imports: [FloatLabel, FormsModule, InputNumber, SettlementPipe, SIGNAL_FORM],
  templateUrl: './valuable-line-fields.html',
})
export class ValuableLineFields {
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  readonly quantity = input.required<Field<number | null>>();
  readonly unitPrice = input.required<Field<number | null>>();

  /** What is being counted — it decides the unit, the decimals, and nothing else here. */
  readonly kind = input.required<ValuableKind>();

  /** The money the document is written in: what the price is quoted in, and what the rate is. */
  readonly currency = input.required<DisplayCurrency>();

  /**
   * What the *quantity* counts, when the line is cash — the banknote's own currency, which is the
   * one thing on this form that is not the document's.
   *
   * <p>Ignored for every other kind: a gram is a gram and a çeyrek is a çeyrek, and both are named
   * by {@link kind} alone. Null is the honest value while a cash line has no currency picked yet.</p>
   */
  readonly quantityUnit = input<SettlementUnit | null>(null);

  /** Hides the price: money already in the document's currency has no rate. */
  readonly pricedAtPar = input(false);

  /** The market figure behind the filled-in price, or null when nothing quotes this valuable. */
  readonly rate = input<number | null>(null);
  readonly isQuoting = input(false);

  /**
   * What one unit is worth at the shop's own rates, or null when nothing quotes it.
   *
   * <p>Lives here rather than in a note component of its own because both dialogs already share this
   * one: the sell side asks the same question from the other end — a çeyrek let go under the shop's
   * asking price loses exactly what a hurda taken under its milyem gains.</p>
   */
  readonly standardUnitPrice = input<number | null>(null);

  /**
   * True when the shop is taking this in rather than handing it out.
   *
   * <p>Only the gain's sign depends on it, and only that. Getting it wrong would print a hurda bought
   * cheaply as a loss — a figure that looks like a mistake in the arithmetic rather than in the flag,
   * which is why it is stated rather than inferred from the kind.</p>
   */
  readonly buying = input(false);

  /**
   * What the drawer can still give out, already formatted in this kind's own unit — "3 adet",
   * "14,20 gr", "12.400,00 ₺". Printed under the quantity, which is the number it caps.
   *
   * <p>Null on the buy side, and that is the whole rule: what the till <i>receives</i> is never
   * limited by what it already holds, so the tender dialog passes nothing and the line never
   * appears. Pre-formatted rather than a number, because only the caller knows which valuable is
   * being counted and therefore whether "3" means pieces, grams or lira.</p>
   */
  readonly onHand = input<string | null>(null);

  /** Distinguishes these inputs when a screen shows more than one line form. */
  readonly idPrefix = input('line');

  /**
   * Whether to print the figure the two boxes multiply out to.
   *
   * <p>On by default, and off for a card: there the bank takes its cut before the shop sees the
   * money, so this row is neither of the two figures that matter and naming it "satır tutarı" would
   * name it after a number the fiş will not use. The card block prints the pair itself.</p>
   */
  readonly showTotal = input(true);

  /**
   * The ISO code the quantity box formats in, or null when the quantity is not money.
   *
   * <p>Guarded on {@link isMetalUnit} as well as on the kind: `SettlementUnit` spans grams as well as
   * currencies, and `Intl.NumberFormat` throws a `RangeError` on "PureGoldGram" — thrown inside
   * change detection, which tears down the dialog rather than one field. The picker only offers
   * banknotes here, so this cannot fire today; it is what keeps that true if it ever stops being.</p>
   */
  protected readonly quantityCurrency = computed<SettlementUnit | null>(() => {
    if (!needsCurrency(this.kind())) return null;

    const unit = this.quantityUnit();

    return unit !== null && !isMetalUnit(unit) ? unit : null;
  });

  protected readonly quantityMode = computed<InputNumberMode>(() =>
    this.quantityCurrency() !== null ? 'currency' : 'decimal',
  );

  /**
   * The unit written after the number, for the things money has no symbol for.
   *
   * Empty for cash, where {@link quantityMode} already prints the symbol — and prints it where the
   * locale wants it, which is before the number in en-US and after it in tr-TR.
   */
  protected readonly quantitySuffix = computed(() => {
    if (this.quantityCurrency() !== null) return '';

    return isCountedInPieces(this.kind())
      ? ` ${this.t('valuable.pieces')}`
      : ` ${this.t('valuable.grams')}`;
  });

  protected readonly quantityFractionDigits = computed(() => quantityDigits(this.kind()));

  // ── The row's own money ──────────────────────────────────────────────

  /** What the two boxes above come to. The same arithmetic the basket and the fiş will apply. */
  protected readonly lineTotal = computed(() =>
    lineTotalOf(this.quantity()().value(), this.unitPrice()().value()),
  );

  /**
   * The shop's own value for this line, and what the counter has agreed instead.
   *
   * <p>Null while they are the same number, which is the ordinary case and the one where printing
   * both would be noise — and always the case for money in the fiş's own currency, whose standard is
   * its face. A jeweler only wants to see this when there is a gap to argue about.</p>
   *
   * <p>The <b>sign is read from the seller's side of the counter</b>: taking metal in for less than
   * it is worth is a gain, letting it go for less is a loss, and the two are the same subtraction
   * with the operands swapped. {@link buying} says which.</p>
   */
  protected readonly standardValue = computed(() => {
    const unitPrice = this.standardUnitPrice();
    const quantity = this.quantity()().value();

    if (unitPrice === null || quantity === null || this.pricedAtPar()) return null;

    const standard = lineTotalOf(quantity, unitPrice);
    const agreed = this.lineTotal();

    if (standard === agreed) return null;

    return { standard, gain: this.buying() ? standard - agreed : agreed - standard };
  });

  /**
   * What the total box holds while it is being typed in.
   *
   * <p>Re-seeded from {@link lineTotal}, so editing the quantity or the price moves it — and left
   * alone while the seller types, because nothing they type changes the two fields it derives from
   * until {@link commitTotal} runs.</p>
   */
  protected readonly totalDraft = linkedSignal(() => this.lineTotal());

  /**
   * True while the total is a number in its own right rather than a second view of the quantity.
   *
   * <p>Par money — lira against a lira fiş — has its unit price pinned to 1 and hidden, so the
   * amount box <i>is</i> the total. Letting this one write back would fight that pin: it would set a
   * unit price the quote re-pins to 1 on its next pass, and the figure the seller typed would
   * silently revert.</p>
   */
  protected readonly totalEditable = computed(() => !this.pricedAtPar());

  /**
   * Works an agreed total back into a unit price, on blur rather than on every keystroke.
   *
   * <p>A jeweler settles a price per piece and a price for the whole lot with equal ease, and only
   * the first was typeable. Only the unit price is stored and only it is sent: the fiş derives every
   * total from the rounded price, and a total travelling separately would print a line whose own
   * arithmetic does not add up.</p>
   *
   * <p><b>The total can therefore land a kuruş off what was typed</b>, and that is the honest
   * answer: three pieces at 34.000 is 11.333,33 each, which comes back to 33.999,99. Snapping to it
   * is what keeps the printed line self-consistent. On blur, not per keystroke, or the box would
   * round and rewrite itself under the cursor after every digit.</p>
   */
  protected commitTotal(): void {
    const typed = this.totalDraft();
    const quantity = this.quantity()().value();

    // Nothing to divide by, and nothing to divide: leave the price alone and show what it makes.
    if (typed !== null && quantity !== null && quantity > 0) {
      this.unitPrice()().value.set(round(typed / quantity));

      // `markAsDirty`, and it is not cosmetic. A programmatic `value.set` leaves the field pristine,
      // and `injectValuableQuote` fills a pristine price from the feed every fifteen seconds — so a
      // total the two of them had just agreed was silently replaced by the market rate a moment
      // later. A price derived from a figure the seller typed is a negotiated price.
      this.unitPrice()().markAsDirty();
    }

    // Explicit, because the re-seed alone is not enough: a typed 34.000 that rounds to the price the
    // line already had leaves `lineTotal` unchanged, so nothing re-seeds and the box would keep
    // showing a total the line does not come to.
    this.totalDraft.set(this.lineTotal());
  }
}
