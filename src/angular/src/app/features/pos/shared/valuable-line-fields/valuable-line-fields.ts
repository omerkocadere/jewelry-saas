import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { Field } from '@angular/forms/signals';
import type { DisplayCurrency, SettlementUnit, ValuableKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM } from '@shared/forms';
import { isMetalUnit, SettlementPipe } from '@shared/valuables/settlement';
import { isCountedInPieces, needsCurrency } from '@shared/valuables/valuable';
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
  imports: [FloatLabel, InputNumber, SettlementPipe, SIGNAL_FORM],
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

  /** Coins are whole things. Half a çeyrek is not a thing a drawer can hold. */
  protected readonly quantityFractionDigits = computed(() =>
    isCountedInPieces(this.kind()) ? 0 : 2,
  );
}
