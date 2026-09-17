import { Component, computed, input } from '@angular/core';
import type { DisplayCurrency, ProductFineCostDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, FinePipe, SettlementPipe } from '@shared/money';
import { Explain } from '@shared/ui';

/**
 * What a piece cost the shop and what it is meant to fetch, in the has of its own metal.
 *
 * <p>Three figures a jeweler checks by hand — <c>(0,100 + 0,585) × 2,00 = 1,370</c> — and the reason
 * they are in has rather than lira: the cost of a ring does not change because gold moved this
 * morning. The lira label beside the target is the same figure at today's rate, and it does. A silver
 * piece reads in has gümüş, the unit its fiş counts it in; the two metals are never converted into
 * each other.</p>
 *
 * <p><b>The cost carries its own arithmetic.</b> A jeweler reading 5,131 has no way to see the ring's
 * 4,626 grams of gold and the 0,505 the labour came to: the screen gives the two milyem that produced
 * them and then jumps to the sum. The line under the cost is that subtraction, written out.</p>
 *
 * <p><b>Draws nothing when the figures are absent.</b> The server withholds them from anyone who may
 * not see what the shop paid, and a fixed-cost piece has none — its cost is money. Both arrive as
 * null, and a component that rendered 0,000 for either would report a piece that cost nothing.</p>
 */
@Component({
  selector: 'app-product-has-figures',
  imports: [Explain, FineGramPipe, FinePipe, SettlementPipe],
  templateUrl: './product-has-figures.html',
})
export class ProductHasFigures {
  protected readonly t = injectT();

  /** Cost and target, with the metal they are counted in. */
  readonly figures = input<ProductFineCostDto | null | undefined>(null);

  /**
   * The metal half of the cost — net weight at its hallmark, before labour, in the same metal as
   * {@link figures}.
   */
  readonly metal = input<number | null | undefined>(null);

  /** The money the lira equivalent is printed in — the tenant's display currency. */
  readonly currency = input<DisplayCurrency>('TRY');

  /** Today's price of the target, so the label and the has figure are visibly the same thing. */
  readonly price = input<number | null | undefined>(null);

  /** The gap the label was set to earn: target less cost. Derived, never a third figure to keep in step. */
  protected readonly targetProfit = computed(() => {
    const figures = this.figures();
    return figures ? figures.target - figures.cost : null;
  });

  /**
   * What the cost is made of: the metal in the piece, and the labour as the rest.
   *
   * <p>Labour is a subtraction, not its own product of weight and milyem, so the two parts always add
   * back to the cost printed above them. Rounded separately they can differ from it by a thousandth,
   * and a jeweler checking the line by hand would be right to distrust the whole block.</p>
   */
  protected readonly costParts = computed(() => {
    const figures = this.figures();
    const metal = this.metal();
    if (!figures || metal === null || metal === undefined) return null;

    return {
      metal,
      metalKey: `productDetail.costMetal.${figures.unit}`,
      workmanship: figures.cost - metal,
    };
  });
}
