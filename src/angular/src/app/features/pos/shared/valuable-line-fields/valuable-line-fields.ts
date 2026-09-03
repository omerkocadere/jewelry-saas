import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { Field } from '@angular/forms/signals';
import type { DisplayCurrency, PriceBasis, SettlementUnit, ValuableKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SellerLimits } from '../seller-limits';
import { SIGNAL_FORM } from '@shared/forms';
import { SettlementPipe } from '@shared/money';
import { quantityCurrency, quantityDigits, quantitySuffixKey } from '@shared/valuables/valuable';
import { priceLine, round } from '../sale-draft';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { SelectButton } from 'primeng/selectbutton';
import type { InputNumberMode } from 'primeng/types/inputnumber';

/**
 * How much, and at what price — the two numbers every POS line comes down to.
 *
 * <p>Both dialogs asked for them with their own copy of this markup, so the same fix had to be made
 * twice on the same afternoon and the unit they count in could drift apart. What the quantity is
 * called ("gram", "adet", "$") and how many decimals it takes both follow from the kind, and that
 * rule has one home.</p>
 *
 * <p><b>One price box, and the seller says which figure it is.</b> A jeweler settles a line either
 * way — "gramını 3.850'den" or "bu partiye 10.000" — and both are ordinary. There used to be two
 * editable boxes, a unit price and a total, with the total quietly dividing itself back into the
 * price on blur; the seller could not tell which one the fiş would believe, and the answer was always
 * the price. A lot of 2,60 gr agreed at 10.000 reached the document as 9.999,99, and the lost kuruş
 * turned up on whichever line was filled next.</p>
 *
 * <p>So the basis is a control rather than a guess, and the figure the seller did <i>not</i> type is
 * printed under the box as a read-only result. Under `Lot` that derived unit price is an explanation
 * and need not multiply back — see `LinePricing`, which owns the arithmetic on both sides of the
 * wire.</p>
 *
 * <p><b>Every box here says what it is denominated in.</b> The price is the document's money and the
 * quantity of a cash line is the banknote's, and the two are routinely different — 100 $ at 41,20 ₺.
 * `mode="currency"` is what PrimeNG's InputNumber offers for exactly this, and it places the symbol
 * where each locale puts it.</p>
 *
 * <p><b>The price disappears for money in the document's own currency.</b> A lira against a lira has
 * no rate, so a field that could only ever read 1,00 is one more thing to read and one more thing to
 * mistype — and with it goes the basis, which has nothing left to choose between.</p>
 */
@Component({
  selector: 'app-valuable-line-fields',
  imports: [FloatLabel, InputNumber, SelectButton, SettlementPipe, SIGNAL_FORM],
  templateUrl: './valuable-line-fields.html',
})
export class ValuableLineFields {
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  readonly quantity = input.required<Field<number | null>>();

  /** Which figure {@link price} is. Hidden and irrelevant while {@link pricedAtPar}. */
  readonly basis = input.required<Field<PriceBasis>>();

  /** The one figure the seller types: a unit price, or the whole line's money. */
  readonly price = input.required<Field<number | null>>();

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
   * Whether to print the figure the line resolves to.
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
  protected readonly quantityCurrency = computed(() =>
    quantityCurrency(this.kind(), this.quantityUnit()),
  );

  protected readonly quantityMode = computed<InputNumberMode>(() =>
    this.quantityCurrency() !== null ? 'currency' : 'decimal',
  );

  /** The unit written after the number, for the things money has no symbol for. */
  protected readonly quantitySuffix = computed(() => {
    const key = quantitySuffixKey(this.kind());

    return key === null ? '' : ` ${this.t(key)}`;
  });

  protected readonly quantityFractionDigits = computed(() => quantityDigits(this.kind()));

  // ── The row's own money ──────────────────────────────────────────────

  protected readonly basisOptions = computed(() =>
    (['PerUnit', 'Lot'] as const).map((value) => ({
      value,
      label: this.t(`sale.priceBasis.${value}`),
    })),
  );

  protected readonly isLot = computed(() => this.basis()().value() === 'Lot');

  /**
   * Re-states the price in what the new basis means, instead of letting the number change meaning
   * under the seller.
   *
   * <p>Tapping "Toplam" with 3.990 a gram in the box has to leave 10.374 in it — the same money said
   * the other way. Without this the line silently became "₺3.990 for 2,60 gram", a figure nobody
   * typed and nothing on screen disagreed with.</p>
   *
   * <p>Marked dirty because a converted figure came from one the counter negotiated:
   * {@link injectValuableQuote} refills a pristine price from the feed every fifteen seconds, and it
   * would land on top of this within the same breath.</p>
   */
  protected convertPrice(basis: PriceBasis): void {
    const quantity = this.quantity()().value();
    const price = this.price()().value();

    // Nothing to convert with, and nothing to convert: an untouched line will be typed over anyway.
    if (quantity === null || price === null || quantity <= 0) return;

    this.price()().value.set(basis === 'Lot' ? round(price * quantity) : round(price / quantity));
    this.price()().markAsDirty();
  }

  /**
   * The line's three figures, or null while either half is still missing.
   *
   * <p>Shares {@link priceLine} with the basket and, through it, the same rule the fiş will apply.
   * A dialog that rounded differently would show one number and add another, and the two are read
   * within a second of each other.</p>
   */
  protected readonly pricing = computed(() => {
    const quantity = this.quantity()().value();
    const price = this.price()().value();

    return quantity !== null && price !== null && quantity > 0
      ? priceLine(this.basis()().value(), quantity, price)
      : null;
  });

  /**
   * The figure the seller did not type: the line's total under `PerUnit`, the unit price under `Lot`.
   *
   * <p>Read-only, because there is exactly one editable price now. Printing the one they entered back
   * at them would say nothing; printing the other is the only thing on this form they cannot work out
   * in their head at a counter.</p>
   */
  protected readonly derived = computed(() => {
    const pricing = this.pricing();
    if (pricing === null) return null;

    return this.isLot()
      ? { label: this.t('sale.unitPrice'), value: pricing.unitPrice }
      : { label: this.t('sale.lineTotal'), value: pricing.amount };
  });

  /**
   * The shop's own value for this line, and what the counter has agreed instead.
   *
   * <p>Null while they are the same number, which is the ordinary case and the one where printing
   * both would be noise — and always the case for money in the fiş's own currency, whose standard is
   * its face. A jeweler only wants to see this when there is a gap to argue about.</p>
   *
   * <p>The shop's own figure is always a <i>rate</i> times a quantity, whatever basis the counter
   * settled on: a milyem is a price per gram and never a price for the lot.</p>
   *
   * <p>The <b>sign is read from the seller's side of the counter</b>: taking metal in for less than
   * it is worth is a gain, letting it go for less is a loss, and the two are the same subtraction
   * with the operands swapped. {@link buying} says which.</p>
   */
  protected readonly standardValue = computed(() => {
    const unitPrice = this.standardUnitPrice();
    const quantity = this.quantity()().value();
    const pricing = this.pricing();

    if (unitPrice === null || quantity === null || pricing === null || this.pricedAtPar()) {
      return null;
    }

    const standard = priceLine('PerUnit', quantity, unitPrice).amount;
    const agreed = pricing.amount;

    if (standard === agreed) return null;

    return { standard, gain: this.buying() ? standard - agreed : agreed - standard };
  });

  private readonly limits = inject(SellerLimits);

  /**
   * The most this line may be taken in for, and whether the counter has gone past it.
   *
   * <p>Buying only. On the sell side the shop's figure is the label and the limit is a floor, which
   * the product dialog owns — a valuable let go is priced off a live quote and has no label to be
   * under.</p>
   *
   * <p>Null for an owner, who has no limit, and null when nothing quotes the line: a limit derived
   * from a figure that is not there would be a number invented to constrain somebody.</p>
   */
  protected readonly ceiling = computed(() => {
    if (!this.buying() || this.pricedAtPar()) return null;

    const standard = this.standardValue()?.standard;
    const limit = this.limits.ceilingOver(standard);

    if (limit === null) return null;

    return { limit, exceeded: (this.pricing()?.amount ?? 0) > limit };
  });
}
