import { formatPercent } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import { injectT } from '@core/i18n';
import { FinePipe, formatGrams } from '@shared/money';
import { MeterGroup } from 'primeng/metergroup';
import { TableModule } from 'primeng/table';
import type { MetalType } from '@core/api/models';
import { REGISTER_METER_COLOR, type RegisterFigure } from '../register-figures';

/** One line of what the tenant holds, with every decision already made. */
export interface Holding {
  readonly key: string;
  /** The glyph and its tone, as whole class names — `ki-coin text-tender-gold`. */
  readonly icon: string;
  readonly label: string;
  /** How much of it, in its own unit — "19 adet", "13.000,00 gr". */
  readonly quantity: string;
  /**
   * What the pieces weighed on the scale, bare — only a row of pieces has one. The table draws the
   * column when any row has it, and names its unit in the heading.
   */
  readonly weight: string | null;
  /** The has these count for; `null` when the row has none to state or it is withheld. */
  readonly fine: RegisterFigure | null;
  /** Its part of its section's own register, 0–1; `null` when no bar is drawn. */
  readonly share: number | null;
}

/** Half the headline bar's thickness: a row's bar is a hint beside its figure. */
const ROW_METER_TOKENS = { meters: { size: '0.25rem' } };

/**
 * The shortest a bar with anything in it is drawn, in percent of the track.
 *
 * <p>10 ayar at 1,670 has on a shelf of 2.390 is 0.07% — true to scale that is under a pixel, and the
 * owner read the row with no visible bar as a row the screen had forgotten. A sliver says "a little"
 * where nothing said "missing"; the figure beside it stays the exact one.</p>
 */
const MIN_VISIBLE_PERCENT = 1;

/**
 * What a card holds, as a table: one row per holding, a column for each thing a jeweler reads off it —
 * how much, how many grams on the scale, the has it counts for, and its share of the section.
 *
 * <p><b>The bar is why the share column is more than a number.</b> A column of four-digit figures
 * answers "how much of each"; the owner opening this screen is also asking "where is most of it", and
 * the bar answers that at a glance. The drawers and the shelves both draw it, so it is drawn once. When
 * a row has one at all is <code>withShares</code>' decision, not this component's.</p>
 *
 * <p><b>A card too narrow for a column apiece</b> (a phone) keeps the name, the has and the percentage;
 * the quantity and the weight drop under the name, as the dashboard's lists do, and the bar waits for
 * the room to draw it. The cut follows the card's own width, never the viewport's.</p>
 */
@Component({
  selector: 'app-holdings-table',
  imports: [FinePipe, MeterGroup, TableModule],
  host: { class: 'block' },
  templateUrl: './holdings-table.html',
})
export class HoldingsTable {
  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);
  protected readonly meterTokens = ROW_METER_TOKENS;

  readonly holdings = input.required<readonly Holding[]>();

  /** What the first column is called — the hallmark on the shelves, the kind of valuable in a drawer. */
  readonly heading = input.required<string>();

  protected readonly showsWeight = computed(() => this.holdings().some((h) => h.weight !== null));

  /**
   * The has columns: one per metal the rows hold, gold first. Has gümüş never joins has altın, so a
   * table holding both draws two columns and names each in its heading — the figures stay bare, as on
   * the dashboard's lists — and a table of one metal has the one column, headed plain "Has".
   */
  protected readonly metals = computed<MetalType[]>(() => {
    const held = (['Gold', 'Silver'] as const).filter((metal) =>
      this.holdings().some((h) => h.fine?.metal === metal),
    );

    return held.length > 0 ? held : ['Gold'];
  });

  protected readonly rows = computed(() =>
    this.holdings().map((holding) => {
      const { fine, share } = holding;
      const percent = share !== null && share > 0 ? Math.max(share * 100, MIN_VISIBLE_PERCENT) : 0;

      return {
        ...holding,
        // What the two hidden columns say, where they are hidden.
        detail: holding.weight
          ? `${holding.quantity} · ${holding.weight} ${this.t('common.gramUnit')}`
          : holding.quantity,
        fineText: fine ? formatGrams(fine.value, this.locale) : null,
        shareText: share === null ? null : formatPercent(share, this.locale, '1.0-0'),
        meter:
          fine && share !== null
            ? [{ value: percent, color: REGISTER_METER_COLOR[fine.metal] }]
            : null,
      };
    }),
  );
}
