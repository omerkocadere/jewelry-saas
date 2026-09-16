import { Component, input } from '@angular/core';
import type { ProfitAmountDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, isMetalUnit, SettlementPipe, signToneClass } from '@shared/money';

/**
 * What a fiş or a period earned, one figure per unit — "+0,054 has altın · +100,00 €".
 *
 * <p><b>Side by side, never added.</b> A gold fiş earns has altın, a silver one has gümüş and a watch
 * earns money in the currency it was bought in. The server sends one row per unit and this draws
 * them in the order they came, each in its own register: fine grams at three decimals, money with
 * its symbol.</p>
 *
 * <p>Inline, so it sits wherever a single figure used to — a tile, a list row, the fiş's own total.
 * At 375 px two units wrap onto two lines rather than pushing the row sideways.</p>
 *
 * <p>Presentational: whether the reader may see these at all is the server's decision, and an empty
 * list draws nothing.</p>
 */
@Component({
  selector: 'app-profit-amounts',
  imports: [FineGramPipe, SettlementPipe],
  template: `
    <span class="inline-flex flex-wrap items-baseline justify-end gap-x-2 tabular-nums">
      @for (row of profits(); track row.unit; let last = $last) {
        <span [class]="signTone(row.amount)">
          @if (isMetal(row.unit)) {
            {{ row.amount | fineGram: true }} {{ t('settlementUnit.' + row.unit) }}
          } @else {
            {{ row.amount | settlement: row.unit }}
          }
        </span>
        @if (!last) {
          <span class="text-muted-color" aria-hidden="true">·</span>
        }
      }
    </span>
  `,
})
export class ProfitAmounts {
  /** Positive is better — the ordinary rule, and the inverse of a balance's colouring. */
  protected readonly signTone = signToneClass;

  protected readonly isMetal = isMetalUnit;

  protected readonly t = injectT();

  readonly profits = input.required<readonly ProfitAmountDto[]>();
}
