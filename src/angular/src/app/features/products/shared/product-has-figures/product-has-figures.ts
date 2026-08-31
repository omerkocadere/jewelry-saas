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
}
