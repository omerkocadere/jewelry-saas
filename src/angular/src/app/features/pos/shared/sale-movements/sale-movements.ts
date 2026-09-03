import { DecimalPipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  LOCALE_ID,
} from '@angular/core';
import type { SaleDocumentDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { Explain } from '@shared/ui';
import { FineGramPipe, SettlementPipe, signToneClass } from '@shared/money';
import { ValuableNamer } from '@shared/valuables/valuable';
import { Tag } from 'primeng/tag';
import { toMovementRows, type MovementDirection } from '../movement-rows';

/**
 * One side of a fiş — what the drawer gave, or what it took — with what that side is worth and what
 * it earned.
 *
 * <p><b>Two of these, never one.</b> A jeweler reads a fiş as two columns, and the document agrees:
 * it stores <c>ItemsTotal</c> against <c>TendersTotal</c> and <c>ItemProfitPureGold</c> against
 * <c>TenderProfitPureGold</c>. A single merged list was tried and flattened that; the reader then had
 * to separate by eye the two things the shop reasons about apart — what selling made, and what buying
 * made.</p>
 *
 * <p><b>Each side carries its own footer</b>, so neither total has to be reconstructed from the rows
 * above it. The grand total lives once, below both, on the screen that owns them.</p>
 *
 * <p>375 px first: the two sides stack, and inside each one a movement is a code, a name, an amount
 * and — for the shop's own eyes — what it earned. One shape at every width, because it already fits
 * the narrowest: the code and name take the room they need, the two figures stack in a fixed column
 * on the right. No table anywhere — a table would push the page sideways on the screen the seller
 * actually holds, and the widest thing on it is a product name that wraps perfectly well.</p>
 */
@Component({
  selector: 'app-sale-movements',
  imports: [Explain, DecimalPipe, FineGramPipe, SettlementPipe, Tag],
  templateUrl: './sale-movements.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaleMovements {
  /** Positive is better — the ordinary rule, and the inverse of a balance's colouring. */
  protected readonly signTone = signToneClass;

  private readonly locale = inject(LOCALE_ID);
  private readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly sale = input.required<SaleDocumentDto>();

  /** `out` is what the drawer gave; `in` is what it took. Decides everything else on this card. */
  readonly side = input.required<MovementDirection>();

  /** Withheld from anyone the server withheld the figures from — never merely hidden here. */
  readonly showProfit = input(false);

  protected readonly rows = computed(() =>
    toMovementRows(this.sale(), this.side(), {
      currency: this.sale().currency,
      pureGoldRate: this.sale().pureGoldRate ?? null,
      locale: this.locale,
      namer: this.namer,
      t: this.t,
    }),
  );

  protected readonly isOut = computed(() => this.side() === 'out');

  protected readonly heading = computed(() =>
    this.t(this.isOut() ? 'sale.itemsBasket' : 'sale.tendersBasket'),
  );

  /** The side's money, straight off the document rather than re-added from the rows. */
  protected readonly total = computed(() =>
    this.isOut() ? this.sale().itemsTotal : this.sale().tendersTotal,
  );

  /**
   * What this side earned, or null when the fiş was written with no gold rate to measure against.
   *
   * <p>Null rather than zero: a fiş rung up during a feed outage earned something nobody can size,
   * and printing 0,000 would say it earned nothing.</p>
   */
  protected readonly profit = computed(() => {
    const sale = this.sale();
    if (sale.pureGoldRate === null || sale.pureGoldRate === undefined) return null;

    return this.isOut() ? sale.itemProfitPureGold : sale.tenderProfitPureGold;
  });
}
