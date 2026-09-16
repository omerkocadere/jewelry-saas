import { Component, input } from '@angular/core';
import { injectT } from '@core/i18n';
import type { LegRow } from '@shared/legs/leg-rows';
import { EarningPipe, SettlementPipe, signToneClass } from '@shared/money';
import { Tag } from 'primeng/tag';

/**
 * One side of a fiş — what went out, or what came in — each leg with its code, its money and, for a
 * reader the server let see it, the has it carried.
 *
 * <p><b>Two of these, never one.</b> A jeweler reads a fiş as two columns: Çıkan and Giren. What the
 * fiş earned is not a figure of either — it is the has of one less the has of the other — so it is
 * stated once, under both, by {@link SaleEarnings}.</p>
 *
 * <p>Presentational: the rows arrive with every decision made (`toLegRows`), and a figure the server
 * withheld is simply not on the row. Nothing here asks who is looking.</p>
 *
 * <p>375 px first, and one shape at every width because it already fits the narrowest: the code and
 * the name take the room they need, the money and the has stack in a column on the right. No table —
 * the widest thing here is a product name, and it wraps perfectly well.</p>
 */
@Component({
  selector: 'app-sale-legs',
  imports: [EarningPipe, SettlementPipe, Tag],
  templateUrl: './sale-legs.html',
})
export class SaleLegs {
  protected readonly t = injectT();

  /** Çıkan or Giren — the side's own name, which is also its landmark label. */
  readonly heading = input.required<string>();

  readonly rows = input.required<readonly LegRow[]>();

  /** A piece's profit is a verdict, so it is the one figure on the row that carries a colour. */
  protected readonly signTone = signToneClass;
}
