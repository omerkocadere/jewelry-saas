import { PercentPipe } from '@angular/common';
import { booleanAttribute, Component, computed, input } from '@angular/core';
import { injectT } from '@core/i18n';
import { FineGramPipe, FinePipe, fineUnitKey, type MetalUnit } from '@shared/money';
import { Explain } from '@shared/ui';
import { Card } from 'primeng/card';
import { MeterGroup } from 'primeng/metergroup';

/** One place's part of a tile's total — the drawers, the shelves, the bank. */
export interface SplitPart {
  readonly key: string;
  readonly label: string;
  readonly value: number;
  /** A CSS colour value: MeterGroup takes its colour as a style, not a class. */
  readonly color: string;
}

const SPLIT_METER_TOKENS = { meters: { size: '0.5rem' } };

/**
 * One of Varlıklarım's summary tiles: a heading, the total, and where that total sits.
 *
 * <p><b>Every tile is this one shape</b> — gold, silver and money alike — so the row reads as three
 * answers to one question rather than three cards laid out three ways. The split is the second thing
 * an owner comes for: in a real shop the shelf holds many times what the drawers do, and either half
 * read alone is a fraction the reader does not know is one.</p>
 *
 * <p><b>No bar for a single place.</b> A meter one part fills says nothing, so a shop with no bank
 * account reads its money as one figure. A total of nought draws none either.</p>
 *
 * <p><b>Withheld is stated, never zeroed.</b> A metal total that spends the shelf's işçilik is
 * <code>null</code> for a reader who may not see what the shop paid, and the tile says so in the line
 * given as {@link withheld} rather than printing 0.</p>
 *
 * <p>What only one tile needs — the rate a money figure was divided by, a warning that a line could not
 * be valued — is projected under the split.</p>
 */
@Component({
  selector: 'app-split-tile',
  imports: [Card, Explain, FineGramPipe, FinePipe, MeterGroup, PercentPipe],
  templateUrl: './split-tile.html',
})
export class SplitTile {
  protected readonly t = injectT();
  protected readonly meterTokens = SPLIT_METER_TOKENS;

  readonly title = input.required<string>();
  readonly helpKey = input.required<string>();

  /** The whole, in {@link unit}. <code>null</code> means withheld from this reader. */
  readonly total = input.required<number | null>();
  readonly unit = input.required<MetalUnit>();

  /** A valuation at today's rate rather than metal in hand — printed after "≈". */
  readonly approximate = input(false, { transform: booleanAttribute });

  readonly parts = input.required<readonly SplitPart[]>();

  /** What the tile says in place of a withheld total. */
  readonly withheld = input('');

  protected readonly unitKey = computed(() => fineUnitKey(this.unit()));

  /** Each part with its share of the whole — or <code>null</code> when a bar would say nothing. */
  protected readonly split = computed(() => {
    const total = this.total();
    const parts = this.parts();

    if (!total || parts.length < 2) return null;

    return parts.map((part) => ({ ...part, share: part.value / total }));
  });

  /** `MeterItem[]` as PrimeNG defines it, in percent of the total. */
  protected readonly meter = computed(
    () =>
      this.split()?.map(({ label, share, color }) => ({ label, value: share * 100, color })) ?? [],
  );
}
