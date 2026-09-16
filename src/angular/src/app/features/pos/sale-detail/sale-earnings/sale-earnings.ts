import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { SaleKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { fineUnitOf, fixedCostTotals, legTotals, type LegRow } from '@shared/legs/leg-rows';
import { EarningPipe, formatFine, SettlementPipe, signToneClass } from '@shared/money';
import { Explain } from '@shared/ui';

/**
 * What a fiş earned, written out as the subtraction it is.
 *
 * <p><b>A metal fiş</b> reads Çıkan, Giren, and the difference under a rule: the has that came in less
 * the has that went out, in the fiş's own metal — has altın on a gold fiş, has gümüş on a silver one.
 * The three figures come from one fold over the rows the sides above are drawn from, so they add up on
 * the page, and they add up to what the document stores (`SaleProfitMath.Profit` is the same rule).</p>
 *
 * <p><b>A fixed-cost fiş</b> reads the same shape per currency: what the pieces cost, what they fetched
 * in that currency, and the difference. Currencies are never added together.</p>
 *
 * <p><b>Unknown is said, never guessed.</b> A side with one unvalued leg has no total, and a
 * difference with an unknown side is "hesaplanmadı" — a partial figure would read as a profit and not
 * be one.</p>
 *
 * <p>Whether this is drawn at all is the host's decision, read off the payload: a reader the server
 * withheld the figures from gets no block, not an empty one.</p>
 */
@Component({
  selector: 'app-sale-earnings',
  imports: [EarningPipe, Explain, SettlementPipe],
  templateUrl: './sale-earnings.html',
})
export class SaleEarnings {
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  readonly kind = input.required<SaleKind>();

  /** Both sides of the fiş, as the cards above draw them. */
  readonly rows = input.required<readonly LegRow[]>();

  protected readonly signTone = signToneClass;

  /** The has subtraction, or null on a fixed-cost fiş, which has none. */
  protected readonly metal = computed(() => {
    const unit = fineUnitOf(this.kind());
    if (unit === null) return null;

    const { outgoing, incoming, profit } = legTotals(this.rows());
    const fine = (value: number | null) =>
      value === null ? null : formatFine(value, unit, this.locale, this.t);

    return { unit, outgoing: fine(outgoing), incoming: fine(incoming), profit };
  });

  /** One subtraction per currency the pieces were bought in; null when any piece is unknown. */
  protected readonly fixedCost = computed(() => fixedCostTotals(this.rows()));
}
