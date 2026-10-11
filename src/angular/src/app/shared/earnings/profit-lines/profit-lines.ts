import { Component, input } from '@angular/core';
import type { SettlementUnit } from '@core/api/models';
import { injectT } from '@core/i18n';
import { EarningPipe, signToneClass } from '@shared/money';
import { EmptyState } from '@shared/ui';
import { TableModule } from 'primeng/table';

/** One line of the earnings panel: a name, what it earned in one unit, and on how many fişler. */
export interface ProfitLine {
  readonly key: string;
  readonly label: string;
  readonly unit: SettlementUnit;
  readonly amount: number;
  readonly documentCount: number;
}

/**
 * One list of the earnings panel — the period's totals, the sellers, the stores — as a `p-table`
 * with the same three columns every time.
 *
 * <p><b>Fixed layout, so every list's columns land on the same x</b> and the figures line up down the
 * whole panel, the way the sales lists above it do. The name takes whatever the figures leave and
 * clips rather than pushing them out of the card.</p>
 *
 * <p><b>A container of its own.</b> Whether the fiş count gets a column of its own follows the room
 * *this list* has — the card's width on a phone — and the viewport says neither. Below it the count
 * sits under the name, so a phone keeps the name and the figure on one line.</p>
 *
 * <p>The card around it is the host's: several lists share one.</p>
 */
@Component({
  selector: 'app-profit-lines',
  imports: [EarningPipe, EmptyState, TableModule],
  templateUrl: './profit-lines.html',
})
export class ProfitLines {
  protected readonly t = injectT();

  /** Heads the first column: what these lines are lines *of*. */
  readonly title = input.required<string>();
  /** Not `readonly`: `p-table`'s `value` is a mutable array and the compiler holds it to that. */
  readonly lines = input.required<ProfitLine[]>();

  /** A loss is drawn as one; the figure carries its sign either way. */
  protected readonly signTone = signToneClass;
}
