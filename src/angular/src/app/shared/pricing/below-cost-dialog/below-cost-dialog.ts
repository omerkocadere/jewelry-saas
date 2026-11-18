import { Component, computed, input, model, output } from '@angular/core';
import type { SettlementUnit } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SettlementPipe } from '@shared/money';
import { AppDialog } from '@shared/ui';
import { type BelowCostLine, lossOf, totalLoss } from '../below-cost';

/** A losing line with its loss worked out, so the template does no arithmetic. */
interface DrawnLine extends BelowCostLine {
  readonly loss: number;
  /** Labels the two figures by side: a piece has a cost, something taken in has metal inside it. */
  readonly agreedKey: string;
  readonly crossedKey: string;
}

/**
 * ⭐ "Bu fiyat mağazanın zararına — ne kadar?" — asked with the figures on screen.
 *
 * <p><b>Why this is a component and not a line of text in `ConfirmDialogHelper`.</b> It was that
 * line: "Bu fişte mağazanın zararına giden bir satır var. Yine de tamamlansın mı?" — a sentence that
 * cannot be answered. An owner overruling the tenant's own floor needs to know which line and by how
 * much, because five lira and five thousand are not the same decision, and the shared confirm dialog
 * takes one `message: string` with nowhere to put a table.</p>
 *
 * <p><b>Both doors, one dialog.</b> A piece leaves the shelf from the till and from the product
 * screen's quick sale, and until this was written only the till asked anything at all. Two copies of
 * this question would drift the first time the wording changed, so the screens pass their own
 * sentence and their own row names and share everything else.</p>
 *
 * <p><b>It names the cost, and that is safe here and nowhere else.</b> The server reaches this
 * refusal under `isOwner` alone — staff are stopped by the latitude first, with a different code and
 * no way past — so nobody who cannot already see cost and profit can ever open this dialog. See
 * `PriceRuling.Crossed`.</p>
 *
 * <p>Phone first: each line is a card of its own, three rows stacked, because the three figures are
 * a label and a number and that is not a table worth scrolling sideways.</p>
 */
@Component({
  selector: 'app-below-cost-dialog',
  imports: [AppDialog, SettlementPipe],
  templateUrl: './below-cost-dialog.html',
})
export class BelowCostDialog {
  protected readonly t = injectT();

  readonly visible = model<boolean>(false);

  /** What this screen is asking — the till and the product screen word it differently. */
  readonly question = input.required<string>();

  /**
   * The verb on the confirm button, because the two screens are not doing the same thing: the till
   * completes a fiş, the product screen sells one piece. One label for both would be wrong on one of
   * them, and "tamamla" on a screen with nothing to complete is the wrong one.
   *
   * Defaulted in the template rather than here: a `t(...)` in a field initializer is read once, when
   * the component is constructed, so a dialog left open across a language switch would keep the word
   * it was born with.
   */
  readonly acceptLabel = input<string>();

  /** The losing lines, each already carrying the name this screen calls it by. */
  readonly lines = input.required<readonly BelowCostLine[]>();

  /** The money every figure below is denominated in — the document's own. */
  readonly currency = input.required<SettlementUnit>();

  /** True while the resend is in flight, which locks all four ways out of the dialog. */
  readonly busy = input(false);

  /** The owner means it. The screen resends with `acceptLoss`. */
  readonly accepted = output<void>();

  protected readonly drawn = computed<DrawnLine[]>(() =>
    this.lines().map((line) => ({
      ...line,
      loss: lossOf(line),
      agreedKey: line.side === 'Item' ? 'belowCost.soldAt' : 'belowCost.paid',
      crossedKey: line.side === 'Item' ? 'belowCost.cost' : 'belowCost.metalValue',
    })),
  );

  /**
   * The whole fiş's loss — shown only when more than one line loses, because with a single line it
   * would be the same number twice under two names.
   */
  protected readonly total = computed(() =>
    this.drawn().length > 1 ? totalLoss(this.drawn()) : null,
  );

  protected accept(): void {
    if (!this.busy()) this.accepted.emit();
  }
}
