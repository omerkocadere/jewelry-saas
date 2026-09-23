import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { ShelfAssetRowDto, ShelfAssetsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, formatGrams, SettlementPipe } from '@shared/money';
import { EmptyState, Explain } from '@shared/ui';
import { getKaratLabel } from '@shared/utils/product-helpers';
import { Card } from 'primeng/card';
import { HoldingRow, type Holding } from '../holding-row/holding-row';
import { registerFigure, registersHeld, withShares } from '../register-figures';

/**
 * What the shelves hold: metal by hallmark, and the stock that is not metal at all.
 *
 * <p><b>Two figures a hallmark row and no third between them.</b> The gram is what a scale read; the has
 * is what a fiş would count those pieces at — net gram × (ayar + işçilik), the same figure the dashboard
 * counts the same case at. The row deliberately carries no <i>third</i> figure for the physical metal
 * inside the pieces, so there is nothing to subtract: the difference between the two is the shop's own
 * labour, and side by side it reads as a permanent fake loss on every piece it has ever made.</p>
 *
 * <p><b>The has is absent, not nought, for a reader who may not see what the shop paid.</b> It spends
 * each piece's işçilik, which is the cost, so the server withholds it (<c>ProductConfidentiality</c>) and
 * sends <code>null</code>; the pieces and the grams stay. A withheld figure printed as 0,000 would be the
 * dishonest half of an honest gate — and so would a bar, which is the same figure drawn.</p>
 *
 * <p><b>Fixed-cost stock is an asset here, not an apology.</b> A watch, a strap, a gift item: priced by
 * the piece, holding no gold to weigh, and still stock the shop owns. Its cost may sit here for the
 * reason it may not sit on a hallmark row: there is no metal figure beside it to be subtracted from.</p>
 *
 * <p><b>A missing ayar is a fault, and reads as one.</b> A gram-based piece with no metal, hallmark,
 * weight or işçilik counts for no has at all, and the cure is opening the product and filling the field
 * in. It keeps its place in its hallmark's count and grams, so the note overlaps the rows above it and
 * is never added to anything.</p>
 */
@Component({
  selector: 'app-shelf-assets',
  imports: [Card, EmptyState, Explain, FineGramPipe, HoldingRow, SettlementPipe],
  templateUrl: './shelf-assets.html',
})
export class ShelfAssets {
  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);

  readonly shelf = input.required<ShelfAssetsDto>();

  /** The has the case adds up to, one line per register it holds. */
  protected readonly registers = computed(() =>
    registersHeld(this.shelf().fineCostGoldGrams, this.shelf().fineCostSilverGrams),
  );

  protected readonly holdings = computed(() => {
    const shelf = this.shelf();

    return withShares(
      shelf.rows.map((row) => this.toHolding(row)),
      { Gold: shelf.fineCostGoldGrams, Silver: shelf.fineCostSilverGrams },
    );
  });

  /** Stock priced by the piece, hoisted so the template reads it once rather than three times. */
  protected readonly fixed = computed(() => this.shelf().fixed);

  /**
   * Whether the shelves hold nothing at all. Fixed-cost stock counts: a shop selling only watches has a
   * full shelf and no hallmark row, and "rafta ürün yok" over a dozen of them would erase them.
   */
  protected readonly isEmpty = computed(
    () => this.shelf().rows.length === 0 && this.fixed().productCount === 0,
  );

  private toHolding(row: ShelfAssetRowDto): Omit<Holding, 'share'> {
    // Read off the row's declared metal rather than off whichever figure is non-zero: a hallmark whose
    // every piece is missing a field holds real pieces and a has of nought, and that nought is honest.
    const has = row.metal === 'Gold' ? row.fineCostGoldGrams : row.fineCostSilverGrams;
    const pieces = this.t('assets.pieces', { count: row.productCount });
    const grams = `${formatGrams(row.netWeightGrams, this.locale)} ${this.t('common.gramUnit')}`;

    return {
      // One row per metal and hallmark, which is the grain the server groups at.
      key: row.metal + row.purity,
      icon: row.metal === 'Gold' ? 'pi-tag text-tender-gold' : 'pi-tag text-tender-silver',
      // "14K (585)" — the one label the product screens already use for a hallmark.
      label: getKaratLabel(row.purity),
      detail: `${pieces} · ${grams}`,
      fine: has === null ? null : registerFigure(has, row.metal),
    };
  }
}
