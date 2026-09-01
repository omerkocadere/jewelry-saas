import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import type { DisplayCurrency } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, SettlementPipe } from '@shared/money';
import { Explain } from '@shared/ui';

/**
 * What a piece cost the shop and what it is meant to fetch, in fine gold.
 *
 * <p>Three figures a jeweler checks by hand — <c>(0,100 + 0,585) × 2,00 = 1,370</c> — and the reason
 * they are in has rather than lira: the cost of a ring does not change because gold moved this
 * morning. The lira label beside the target is the same figure at today's rate, and it does.</p>
 *
 * <p><b>The cost carries its own arithmetic.</b> A jeweler reading 5,131 has no way to see the ring's
 * 4,626 grams of gold and the 0,505 the labour came to: the screen gives the two milyem that produced
 * them and then jumps to the sum. The line under the cost is that subtraction, written out.</p>
 *
 * <p><b>Draws nothing when the figures are absent.</b> The server withholds them from anyone who may
 * not see what the shop paid, and cannot compute them at all for a silver or fixed-cost piece while
 * the rate feed is down. Both arrive as null, and a component that rendered 0,000 for either would
 * report a piece that cost nothing.</p>
 */
@Component({
  selector: 'app-product-has-figures',
  imports: [Explain, FineGramPipe, SettlementPipe],
  templateUrl: './product-has-figures.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductHasFigures {
  protected readonly t = injectT();

  readonly cost = input<number | null | undefined>(null);
  readonly target = input<number | null | undefined>(null);

  /**
   * The metal half of the cost — net weight at its hallmark, before labour.
   *
   * <p>Absent for a piece whose cost came from money rather than from its own milyem: a silver one,
   * or a fixed-cost one. There is no metal-and-labour split to draw for those.</p>
   */
  readonly metal = input<number | null | undefined>(null);

  /** The money the lira equivalent is printed in — the tenant's display currency. */
  readonly currency = input<DisplayCurrency>('TRY');

  /** Today's price of the target, so the label and the has figure are visibly the same thing. */
  readonly price = input<number | null | undefined>(null);

  /** Nothing to show. Both figures travel together, so one missing is the whole block missing. */
  protected readonly hidden = computed(
    () =>
      this.cost() === null ||
      this.cost() === undefined ||
      this.target() === null ||
      this.target() === undefined,
  );

  /** The gap the label was set to earn: target less cost. Derived, never a third figure to keep in step. */
  protected readonly targetProfit = computed(() => (this.target() ?? 0) - (this.cost() ?? 0));

  /**
   * What the cost is made of: the gold in the piece, and the labour as the rest.
   *
   * <p>Labour is a subtraction, not its own product of weight and milyem, so the two parts always add
   * back to the cost printed above them. Rounded separately they can differ from it by a thousandth,
   * and a jeweler checking the line by hand would be right to distrust the whole block.</p>
   */
  protected readonly costParts = computed(() => {
    const metal = this.metal();
    const cost = this.cost();
    if (metal === null || metal === undefined || cost === null || cost === undefined) return null;

    return { metal, workmanship: cost - metal };
  });
}
