import { DatePipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { ProductDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SettlementPipe } from '@shared/money';
import { UserName } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';

/**
 * The sale a piece went out on: what it fetched, who rang it, and the fiş that says so.
 *
 * <p><b>The link is the point.</b> A sold piece and the fiş that sold it were two screens with no
 * road between them — the card knew the price and the date, and reaching the document behind them
 * meant scrolling the fiş list for a matching date.</p>
 *
 * <p><b>No profit here.</b> What a fiş earned is the has that came in less the has that went out,
 * a figure of the whole document; no single piece on it owns a share. The fiş itself states it, for
 * a reader who may see it.</p>
 */
@Component({
  selector: 'app-product-sale-outcome',
  imports: [ButtonDirective, DatePipe, RouterLink, SettlementPipe, UserName],
  templateUrl: './product-sale-outcome.html',
})
export class ProductSaleOutcome {
  protected readonly t = injectT();

  readonly product = input.required<ProductDto>();

  /** The fiş holding the piece, or null when it went out loose. */
  protected readonly document = computed(() => this.product().soldOnDocument ?? null);
}
