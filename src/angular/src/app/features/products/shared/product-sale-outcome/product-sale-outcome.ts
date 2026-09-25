import { DatePipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { ProductDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FinePipe, fineMetalUnit, SettlementPipe } from '@shared/money';
import { UserName } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';

/**
 * The sale a piece went out on: what it fetched, what has it counted for, who rang it, and the fiş
 * that says so.
 *
 * <p><b>The link is the point.</b> A sold piece and the fiş that sold it were two screens with no
 * road between them — the card knew the price and the date, and reaching the document behind them
 * meant scrolling the fiş list for a matching date.</p>
 *
 * <p><b>The has is the sealed one, not the spec sheet's.</b> `soldFineValue` is what this sale
 * counted the piece at, fixed at that moment; the cost figure higher up the page is read off the card
 * as it stands today. On a piece sold months ago whose işçilik has since been edited the two differ,
 * and only the sealed one matches the sales report and the fiş. Confidential, like every cost — the
 * server withholds it from anyone who may not see one, and the whole card is admin-only anyway.</p>
 *
 * <p><b>No profit here.</b> What a fiş earned is the has that came in less the has that went out,
 * a figure of the whole document; no single piece on it owns a share. The fiş itself states it, for
 * a reader who may see it.</p>
 */
@Component({
  selector: 'app-product-sale-outcome',
  imports: [ButtonDirective, DatePipe, FinePipe, RouterLink, SettlementPipe, UserName],
  templateUrl: './product-sale-outcome.html',
})
export class ProductSaleOutcome {
  protected readonly t = injectT();

  readonly product = input.required<ProductDto>();

  /** The fiş holding the piece, or null when it went out loose. */
  protected readonly document = computed(() => this.product().soldOnDocument ?? null);

  /**
   * The register the sealed has is written in — the piece's own metal, which is where the server
   * reads it from too. Null for a fixed-cost piece, which carries no has and earns money instead.
   */
  protected readonly soldFineUnit = computed(() => {
    const metal = this.product().metalType;
    return metal ? fineMetalUnit(metal) : null;
  });
}
