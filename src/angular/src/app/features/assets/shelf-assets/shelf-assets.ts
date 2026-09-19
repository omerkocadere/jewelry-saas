import { Component, computed, input } from '@angular/core';
import type { ShelfAssetRowDto, ShelfAssetsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, GramPipe, SettlementPipe } from '@shared/money';
import { EmptyState, Explain } from '@shared/ui';
import { getKaratLabel } from '@shared/utils/product-helpers';
import { Card } from 'primeng/card';
import { registerUnitKey, registersHeld, type RegisterFigure } from '../register-figures';

/**
 * One hallmark's row with every decision already made — the shape the template prints straight.
 *
 * <p>Projected rather than read off the DTO in the template for the reason <code>VaultAssets</code>
 * does it: the label, the tone and the register were three calls per row, each re-run on every
 * change-detection pass for figures that only move when the payload does.</p>
 */
interface ShelfRow {
  readonly key: string;
  readonly hallmark: string;
  readonly tone: string;
  readonly productCount: number;
  readonly netWeightGrams: number;

  /**
   * The row's has, named in its own register — <code>null</code> when it is withheld.
   *
   * <p>Read off the row's declared metal rather than off whichever figure is non-zero: a hallmark whose
   * every piece is missing a field holds a real count of pieces and a has of nought, and that nought is
   * the honest answer for it. The note under the rows says why.</p>
   */
  readonly fine: RegisterFigure | null;
}

/**
 * What the shelves hold: metal by hallmark, and the stock that is not metal at all.
 *
 * <p><b>Two figures a hallmark row and no third between them.</b> The gram is what a scale read; the has
 * is what a fiş would count those pieces at — net gram × (ayar + işçilik), the same figure the dashboard
 * counts the same case at. The row deliberately carries no <i>third</i> column for the physical metal
 * inside the pieces, so there is nothing to subtract: the difference between the two is the shop's own
 * labour, and side by side it reads as a permanent fake loss on every piece it has ever made.</p>
 *
 * <p><b>The has is absent, not nought, for a reader who may not see what the shop paid.</b> It spends
 * each piece's işçilik, which is the cost, so the server withholds it (<c>ProductConfidentiality</c>) and
 * sends <code>null</code>; the pieces and the grams stay, and the explanation sits on the card above. A
 * template that printed a withheld figure as 0,000 would be the dishonest half of an honest gate.</p>
 *
 * <p><b>The heading states the registers the case holds, and only those.</b> It carries no label, so it
 * is read as the card's total — and printing gold alone told a shop trading nothing but silver that it
 * held "0,000 has" over a full case. See {@link registersHeld}.</p>
 *
 * <p><b>Fixed-cost stock is an asset here, not an apology.</b> A watch, a strap, a gift item: priced
 * by the piece rather than by weight, holding no gold to weigh, and until now counted only in a line
 * that said "bu ürün rakamlara dahil değil" — on a screen headed "Varlıklarım". It is stock the shop
 * owns; the only thing missing was somewhere to say so. Its cost may sit here for the reason it may
 * not sit on a hallmark row: there is no metal figure beside it to be subtracted from.</p>
 *
 * <p><b>A missing ayar is a fault, and reads as one.</b> It used to share that line with the watch,
 * which made the whole line unactionable — half of it needed work and half of it never would. A
 * gram-based piece with no metal, no hallmark, no weight — or no işçilik, now that the has spends it —
 * counts for no has at all, and the cure is opening the product and filling the field in. Such a piece
 * keeps its place in its hallmark's count and grams, so the note overlaps the rows above it and is never
 * added to anything.</p>
 */
@Component({
  selector: 'app-shelf-assets',
  imports: [EmptyState, Explain, FineGramPipe, GramPipe, SettlementPipe, Card],
  templateUrl: './shelf-assets.html',
})
export class ShelfAssets {
  protected readonly t = injectT();

  readonly shelf = input.required<ShelfAssetsDto>();

  /** The has the case adds up to, one line per register it holds. */
  protected readonly registers = computed(() =>
    registersHeld(this.shelf().fineCostGoldGrams, this.shelf().fineCostSilverGrams),
  );

  protected readonly rows = computed(() => this.shelf().rows.map(toRow));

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

function toRow(row: ShelfAssetRowDto): ShelfRow {
  const has = row.metal === 'Gold' ? row.fineCostGoldGrams : row.fineCostSilverGrams;

  return {
    // One row per metal and hallmark, which is the grain the server groups at.
    key: row.metal + row.purity,
    // "14K (585)" — the one label the product screens already use for a hallmark.
    hallmark: getKaratLabel(row.purity),
    tone: row.metal === 'Gold' ? 'text-tender-gold' : 'text-tender-silver',
    productCount: row.productCount,
    netWeightGrams: row.netWeightGrams,
    fine: has === null ? null : { value: has, unitKey: registerUnitKey(row.metal) },
  };
}
