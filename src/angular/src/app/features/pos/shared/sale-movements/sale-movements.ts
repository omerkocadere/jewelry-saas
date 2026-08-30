import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import type { SaleDocumentDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, SettlementPipe } from '@shared/money';
import { ValuableNamer } from '@shared/valuables/valuable';
import { Tag } from 'primeng/tag';
import { toMovementRows } from '../movement-rows';

/**
 * A fiş as the counter reads it back: one list of movements, each with its code, its amount and what
 * it earned.
 *
 * <p><b>One list, where the screen used to hold two baskets.</b> The old split existed to keep "what
 * left" apart from "what arrived", and that concern is right — it is just not what a column does. The
 * direction now travels on every row, three times over: in the two-letter code (AS is a sale, NG and
 * HG are receipts), in the arrow, and in the tone. What the split could never show is the thing this
 * screen is now for — that one fiş carries two independent sources of profit, the ring and the hurda,
 * and reading them off two separate cards means adding them up by eye.</p>
 *
 * <p>The totals block below this component is untouched, so the residual is still derivable at a
 * glance: items total, tenders total, and the gap between them.</p>
 *
 * <p><b>The profit column never reaches paper.</b> This screen is also the printed fiş the customer
 * takes away, and what the shop made on their ring is not on it — `data-print="hide"` on the column,
 * on top of the server already withholding the figures from anyone who is not an admin.</p>
 */
@Component({
  selector: 'app-sale-movements',
  imports: [DecimalPipe, FineGramPipe, SettlementPipe, Tag],
  templateUrl: './sale-movements.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaleMovements {
  private readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly sale = input.required<SaleDocumentDto>();

  /**
   * Whether the earnings column is drawn at all.
   *
   * <p>Bound rather than assumed from the payload being null: a fiş rung up during a rate outage has
   * null profit on every line for an admin too, and that reads as "we could not work it out", not as
   * "you may not look".</p>
   */
  readonly showProfit = input(false);

  protected readonly rows = computed(() =>
    toMovementRows(this.sale(), {
      currency: this.sale().currency,
      namer: this.namer,
      t: this.t,
    }),
  );

  /**
   * Every source of profit on the fiş, added up — the figure the whole screen is for.
   *
   * <p>Folded from the rows rather than read off the document's own total so the strip and the list
   * above it cannot disagree: whatever the rows show is what the sum shows.</p>
   */
  protected readonly totalProfit = computed(() =>
    this.rows().reduce((sum, row) => sum + (row.profit ?? 0), 0),
  );

  /** True when at least one row could be scored. Nothing to total otherwise, and no strip to draw. */
  protected readonly hasProfit = computed(() => this.rows().some((row) => row.profit !== null));

  /**
   * The fiş was rung up with no gold rate, so nothing could be scored.
   *
   * <p>Said out loud rather than shown as 0,000, which reads as a sale that made nothing — the
   * opposite of "we do not know". The sale itself was never in doubt: a price two parties agreed does
   * not depend on a feed being up.</p>
   */
  protected readonly rateMissing = computed(
    () => this.showProfit() && this.sale().pureGoldRate === null,
  );

  /** Lines left out of the total because nothing quoted them. Zero is the ordinary case. */
  protected readonly uncostedLines = computed(() => this.sale().uncostedLineCount);
}
