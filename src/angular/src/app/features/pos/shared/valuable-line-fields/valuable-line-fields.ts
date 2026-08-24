import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { Field } from '@angular/forms/signals';
import type { ValuableKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM } from '@shared/forms';
import { isCountedInPieces, needsCurrency } from '@shared/valuables/valuable';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';

/**
 * How much, and at what price — the two numbers every POS line comes down to.
 *
 * <p>Both dialogs asked for them with their own copy of this markup, so the same fix had to be made
 * twice on the same afternoon and the unit they count in could drift apart. What the quantity is
 * called ("gram", "adet", "tutar") and how many decimals it takes both follow from the kind, and
 * that rule now has one home.</p>
 *
 * <p><b>The price disappears for money in the document's own currency.</b> A lira against a lira has
 * no rate, so a field that could only ever read 1,00 is one more thing to read and one more thing to
 * mistype — and the amount takes the whole row instead of sitting in half of one.</p>
 */
@Component({
  selector: 'app-valuable-line-fields',
  imports: [DecimalPipe, FloatLabel, InputNumber, SIGNAL_FORM],
  templateUrl: './valuable-line-fields.html',
})
export class ValuableLineFields {
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  readonly quantity = input.required<Field<number | null>>();
  readonly unitPrice = input.required<Field<number | null>>();

  /** What is being counted — it decides the unit, the decimals, and nothing else here. */
  readonly kind = input.required<ValuableKind>();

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

  protected readonly quantityLabel = computed(() => {
    if (needsCurrency(this.kind())) return this.t('valuable.amount');

    return isCountedInPieces(this.kind()) ? this.t('valuable.pieces') : this.t('valuable.grams');
  });

  /** Coins are whole things. Half a çeyrek is not a thing a drawer can hold. */
  protected readonly quantityFractionDigits = computed(() =>
    isCountedInPieces(this.kind()) ? 0 : 2,
  );
}
