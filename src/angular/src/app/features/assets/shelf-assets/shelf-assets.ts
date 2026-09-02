import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import type { ShelfAssetsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, GramPipe } from '@shared/money';
import { Explain } from '@shared/ui';
import { getKaratLabel } from '@shared/utils/product-helpers';

/**
 * What the shelves hold, by hallmark.
 *
 * <p><b>Two figures a row and no third between them.</b> The gram is what a scale read; the has is
 * the metal inside it. There is deliberately no cost column and therefore no subtraction: a piece's
 * cost carries its işçilik and its metal does not, so the difference would print as a permanent loss
 * equal to the shop's own labour on every piece it has ever made.</p>
 *
 * <p><b>Pieces that hold metal nobody measured are counted, never dropped.</b> A fixed-price watch
 * and a chain with no ayar on file are real stock contributing nothing to the figures above them, and
 * the count is the only thing on the screen that says the totals are short.</p>
 */
@Component({
  selector: 'app-shelf-assets',
  imports: [Explain, FineGramPipe, GramPipe],
  templateUrl: './shelf-assets.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ShelfAssets {
  protected readonly t = injectT();

  /** "14K (585)" — the one label the product screens already use for a hallmark. */
  protected readonly karat = getKaratLabel;

  readonly shelf = input.required<ShelfAssetsDto>();

  protected readonly isEmpty = computed(() => this.shelf().rows.length === 0);
}
