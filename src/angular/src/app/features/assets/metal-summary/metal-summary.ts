import { PercentPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import type { AssetsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, FinePipe, fineUnitKey } from '@shared/money';
import { Explain } from '@shared/ui';
import { Card } from 'primeng/card';
import { MeterGroup } from 'primeng/metergroup';
import { REGISTER_METER_COLOR } from '../register-figures';

/** The shelves' part of the bar — the same gold every row bar on the screen is drawn in. */
const SHELF_GOLD = REGISTER_METER_COLOR.Gold;

/**
 * The drawers' part: the same gold, paler — mixed toward the card rather than made transparent, so the
 * meter's own track never shows through and muddies it in either scheme.
 */
const VAULT_GOLD = `color-mix(in srgb, ${SHELF_GOLD} 45%, var(--p-content-background))`;

const SPLIT_METER_TOKENS = { meters: { size: '0.5rem' } };

/**
 * ⭐ The answer the screen exists for — "elimde kaç gram altın var" — and where it sits.
 *
 * <p><b>The split is the second thing the owner came for.</b> In a real shop the shelf holds many times
 * what the drawers do, and a jeweler reading either half alone is reading a fraction without knowing it.
 * So the total comes with a bar and, under it, both halves named and given their share — the drawers'
 * part and the shelves' part of one figure, never two unrelated numbers.</p>
 *
 * <p><b>Silver is on the same card, in its own register.</b> Two metals, two figures; never added.</p>
 *
 * <p><b>Withheld is stated, not zeroed.</b> The headline contains the shelf's has, which spends each
 * piece's işçilik and is withheld from a reader who may not see what the shop paid — and the headline
 * goes with it, since the drawer half stays visible and one subtraction would give the hidden half
 * straight back. The card prints the one line saying so instead.</p>
 */
@Component({
  selector: 'app-metal-summary',
  imports: [Card, Explain, FineGramPipe, FinePipe, MeterGroup, PercentPipe],
  templateUrl: './metal-summary.html',
})
export class MetalSummary {
  protected readonly t = injectT();
  /** The headline's unit, drawn apart from its figure in a lighter weight — the only split one. */
  protected readonly goldUnitKey = fineUnitKey('PureGoldGram');
  protected readonly meterTokens = SPLIT_METER_TOKENS;

  readonly assets = input.required<AssetsDto>();

  /**
   * The drawers' part and the shelves' part of the gold, each with its share of the whole.
   *
   * <p><code>null</code> when there is nothing to divide: a withheld total has no parts to show, and a
   * shop holding no gold has no bar to draw — a meter of two noughts says nothing.</p>
   */
  protected readonly split = computed(() => {
    const assets = this.assets();
    const total = assets.fineGoldGrams;

    if (!total) return null;

    return [
      {
        key: 'vault',
        label: this.t('assets.inVault'),
        value: assets.vault.fineGoldGrams,
        color: VAULT_GOLD,
      },
      {
        key: 'shelf',
        label: this.t('assets.onShelf'),
        value: assets.shelf.fineCostGoldGrams ?? 0,
        color: SHELF_GOLD,
      },
    ].map((part) => ({ ...part, share: part.value / total }));
  });

  /** `MeterItem[]` as PrimeNG defines it, in percent of the total. */
  protected readonly meter = computed(
    () =>
      this.split()?.map(({ label, share, color }) => ({ label, value: share * 100, color })) ?? [],
  );
}
