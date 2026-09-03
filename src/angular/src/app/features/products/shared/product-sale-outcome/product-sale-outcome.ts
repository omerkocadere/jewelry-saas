import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { ProductDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, SettlementPipe, signToneClass } from '@shared/money';
import { Explain, UserName } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';

/**
 * The sale a piece went out on: what it fetched, who rang it, and what the shop actually made.
 *
 * <p><b>The link is the point.</b> A sold piece and the fiş that sold it were two screens with no
 * road between them — the card knew the price and the date, and reaching the document behind them
 * meant scrolling the fiş list for a matching date. Everything else here is the same journey the
 * card already invited and never completed.</p>
 *
 * <p><b>Two groups, and the second is not always there.</b> Price, seller and date are stamped onto
 * the product by <c>MarkSold</c> and exist on every sold piece. The has figures come from the sale
 * line and are absent for a fiş written while the rate feed was down; the group goes with them rather
 * than printing zeros, and says why.</p>
 *
 * <p>Who may see any of it is the server's decision — the outcome is withheld from a caller who may
 * not see what the shop makes, exactly as the target margin is. This component draws what it is
 * given.</p>
 */
@Component({
  selector: 'app-product-sale-outcome',
  imports: [ButtonDirective, DatePipe, Explain, FineGramPipe, RouterLink, SettlementPipe, UserName],
  templateUrl: './product-sale-outcome.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductSaleOutcome {
  /** Positive is better — the ordinary rule, and the inverse of a balance's colouring. */
  protected readonly signTone = signToneClass;

  protected readonly t = injectT();

  readonly product = input.required<ProductDto>();

  protected readonly outcome = computed(() => this.product().saleOutcome ?? null);

  /**
   * The sale's own figures, or null when the line was never costed.
   *
   * <p>They travel together: a realised figure beside an absent profit reads as a piece that earned
   * nothing, which is the one thing it does not mean.</p>
   */
  protected readonly figures = computed(() => {
    const outcome = this.outcome();
    if (!outcome) return null;

    const { realizedPureGoldGrams: realized, profitPureGoldGrams: profit } = outcome;
    if (realized === null || realized === undefined || profit === null || profit === undefined) {
      return null;
    }

    // Undefined and null both mean "no answer", collapsed here so the template asks one question.
    // A variance is genuinely absent on a line that carried no target of its own.
    return { realized, profit, variance: outcome.targetVariance ?? null };
  });
}
