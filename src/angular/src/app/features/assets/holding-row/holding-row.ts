import { Component, computed, input } from '@angular/core';
import { injectT } from '@core/i18n';
import { FineGramPipe } from '@shared/money';
import { MeterGroup } from 'primeng/metergroup';
import { REGISTER_METER_COLOR, type RegisterFigure } from '../register-figures';

/** One line of what the shop holds, with every decision already made. */
export interface Holding {
  readonly key: string;
  /** The glyph and its tone, as whole class names — `ki-coin text-tender-gold`. */
  readonly icon: string;
  readonly label: string;
  /** How much of it, in its own unit — "19 adet", "761 adet · 1.835,70 gr". */
  readonly detail: string;
  /** The has these count for; `null` when the row has none to state or it is withheld. */
  readonly fine: RegisterFigure | null;
  /** Its part of its section's own register, 0–1; `null` when no bar is drawn. */
  readonly share: number | null;
}

/** Half the headline bar's thickness: a row's bar is a hint under its figure. */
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
 * One holding: a glyph, what it is, how much of it, the has it counts for — and a bar for how much of
 * its section that is.
 *
 * <p><b>The bar is why this is a component.</b> A list of figures answers "how much of each"; the
 * owner opening this screen is also asking "where is most of it", and a column of four-digit numbers
 * does not answer that at a glance. The drawers and the shelves both draw it, so it is drawn once.
 * When it is drawn at all is <code>withShares</code>' decision, not this component's.</p>
 */
@Component({
  selector: 'app-holding-row',
  imports: [FineGramPipe, MeterGroup],
  host: { class: 'flex items-start gap-3' },
  templateUrl: './holding-row.html',
})
export class HoldingRow {
  protected readonly t = injectT();
  protected readonly meterTokens = ROW_METER_TOKENS;

  readonly holding = input.required<Holding>();

  protected readonly meter = computed(() => {
    const { fine, share } = this.holding();

    if (!fine || share === null) return null;

    const percent = share > 0 ? Math.max(share * 100, MIN_VISIBLE_PERCENT) : 0;

    return [{ value: percent, color: REGISTER_METER_COLOR[fine.metal] }];
  });
}
