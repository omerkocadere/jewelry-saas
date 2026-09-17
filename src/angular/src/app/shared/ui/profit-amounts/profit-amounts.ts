import { Component, computed, input } from '@angular/core';
import type { ProfitAmountDto } from '@core/api/models';
import { compareEarningUnits, EarningPipe, signToneClass } from '@shared/money';

/**
 * What a fiş or a seller earned, one figure per unit — "+0,054 has · +100,00 €".
 *
 * <p><b>Side by side, never added.</b> A gold fiş earns has altın, a silver one has gümüş and a watch
 * earns money in the currency it was bought in. The server sends one row per unit; this draws them in
 * the order a jeweler reads them — metals first — each through the one spelling of a profit,
 * {@link EarningPipe}.</p>
 *
 * <p>Inline, so it sits wherever a single figure used to — a list row, a ranking. At 375 px two units
 * wrap onto two lines rather than pushing the row sideways.</p>
 *
 * <p>Presentational: whether the reader may see these at all is the server's decision, and an empty
 * list draws nothing.</p>
 */
@Component({
  selector: 'app-profit-amounts',
  imports: [EarningPipe],
  template: `
    <span class="inline-flex flex-wrap items-baseline justify-end gap-x-2 tabular-nums">
      @for (row of rows(); track row.unit; let last = $last) {
        <span [class]="signTone(row.amount)">{{ row.amount | earning: row.unit }}</span>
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

  readonly profits = input.required<readonly ProfitAmountDto[]>();

  protected readonly rows = computed(() =>
    [...this.profits()].sort((a, b) => compareEarningUnits(a.unit, b.unit)),
  );
}
