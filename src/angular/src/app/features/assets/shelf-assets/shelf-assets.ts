import { Component, computed, input } from '@angular/core';
import type { ShelfAssetsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, GramPipe, SettlementPipe } from '@shared/money';
import { EmptyState, Explain } from '@shared/ui';
import { getKaratLabel } from '@shared/utils/product-helpers';
import { Card } from 'primeng/card';

/**
 * What the shelves hold: metal by hallmark, and the stock that is not metal at all.
 *
 * <p><b>Two figures a hallmark row and no third between them.</b> The gram is what a scale read; the
 * has is the metal inside it. There is deliberately no cost column on those rows and therefore no
 * subtraction: a piece's cost carries its işçilik and its metal does not, so the difference would
 * print as a permanent fake loss equal to the shop's own labour on every piece it has ever made.</p>
 *
 * <p><b>Fixed-cost stock is an asset here, not an apology.</b> A watch, a strap, a gift item: priced
 * by the piece rather than by weight, holding no gold to weigh, and until now counted only in a line
 * that said "bu ürün rakamlara dahil değil" — on a screen headed "Varlıklarım". It is stock the shop
 * owns; the only thing missing was somewhere to say so. Its cost may sit here for the reason it may
 * not sit on a hallmark row: there is no metal figure beside it to be subtracted from.</p>
 *
 * <p><b>A missing ayar is a fault, and reads as one.</b> It used to share that line with the watch,
 * which made the whole line unactionable — half of it needed work and half of it never would. A
 * gram-based piece with no metal, no hallmark or no weight holds real gold the totals above are short
 * by, and the cure is opening the product and filling the field in.</p>
 */
@Component({
  selector: 'app-shelf-assets',
  imports: [EmptyState, Explain, FineGramPipe, GramPipe, SettlementPipe, Card],
  templateUrl: './shelf-assets.html',
})
export class ShelfAssets {
  protected readonly t = injectT();

  /** "14K (585)" — the one label the product screens already use for a hallmark. */
  protected readonly karat = getKaratLabel;

  readonly shelf = input.required<ShelfAssetsDto>();

  /** Stock priced by the piece, hoisted so the template reads it once rather than three times. */
  protected readonly fixed = computed(() => this.shelf().fixed);

  /**
   * Whether the shelves hold nothing at all.
   *
   * <p>Fixed-cost stock counts: a shop selling only watches has a full shelf and no hallmark row, and
   * "rafta ürün yok" over a dozen of them would be the same erasure this component was rewritten to
   * undo.</p>
   */
  protected readonly isEmpty = computed(
    () => this.shelf().rows.length === 0 && this.fixed().productCount === 0,
  );
}
