import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { SaleKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { fineUnitOf, fixedCostTotals, legTotals, type LegRow } from '@shared/legs/leg-rows';
import {
  compareEarningUnits,
  EarningPipe,
  formatFine,
  SettlementPipe,
  signToneClass,
} from '@shared/money';
import { Explain, type ShownEarning } from '@shared/ui';

/**
 * What a fiş earned, written out as the subtraction it is.
 *
 * <p><b>The profit is the document's own.</b> "Kâr" prints the figure the fiş stored when it was
 * written — the one the fiş list, the report and the rankings print too — so there is one rule and one
 * place for it. The legs above supply only what has no stored total: the two sides of the
 * subtraction.</p>
 *
 * <p><b>A metal fiş</b> reads Çıkan, Giren, and the profit under a rule, in the fiş's own metal — has
 * altın on a gold fiş, has gümüş on a silver one.</p>
 *
 * <p><b>A fixed-cost fiş</b> reads the same shape per currency: what the pieces cost, what they
 * fetched in that currency, and the profit the document stored for it. Currencies are never added
 * together.</p>
 *
 * <p><b>Unknown is said, never guessed.</b> A side with one unvalued leg has no total, and a fiş the
 * server could not value reads "Hesaplanmadı".</p>
 *
 * <p>Whether this is drawn at all is the host's decision, read off the payload: a reader the server
 * withheld the figures from, and a cancelled fiş, get no block, not an empty one.</p>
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

  /**
   * What the document stored — one row per unit it earned in — or that the server could not value a
   * leg, and so stored none.
   */
  readonly earning = input.required<ShownEarning>();

  /** The stored profit rows; none when the fiş could not be valued. */
  private readonly profits = computed(() => {
    const earning = this.earning();

    return earning.state === 'computed' ? earning.profits : [];
  });

  protected readonly signTone = signToneClass;

  /** The has subtraction, or null on a fixed-cost fiş, which has none. */
  protected readonly metal = computed(() => {
    const unit = fineUnitOf(this.kind());
    if (unit === null) return null;

    const { outgoing, incoming } = legTotals(this.rows());
    const fine = (value: number | null) =>
      value === null ? null : formatFine(value, unit, this.locale, this.t);
    const stored = this.profits().find((p) => p.unit === unit);

    return {
      unit,
      outgoing: fine(outgoing),
      incoming: fine(incoming),
      profit: stored?.amount ?? null,
    };
  });

  /**
   * One subtraction per currency the fiş earned in: the pieces' cost and sale beside the stored
   * profit. Empty when the fiş stored none, which the template says as "Hesaplanmadı".
   */
  protected readonly fixedCost = computed(() => {
    const sides = fixedCostTotals(this.rows()) ?? [];

    return [...this.profits()]
      .sort((a, b) => compareEarningUnits(a.unit, b.unit))
      .map((profit) => {
        const side = sides.find((s) => s.currency === profit.unit);

        return {
          unit: profit.unit,
          cost: side?.cost ?? null,
          sale: side?.sale ?? null,
          profit: profit.amount,
        };
      });
  });
}
