import { booleanAttribute, Component, input } from '@angular/core';
import { injectT } from '@core/i18n';
import { EarningPipe, SettlementPipe, signToneClass } from '@shared/money';
import { Tag } from 'primeng/tag';
import type { LegRow } from './leg-rows';

/**
 * The lines under a leg's name: a card's own terms, the shop's standard where the counter agreed
 * otherwise, a fixed-cost piece's cost, sale and kâr, and where the leg is when it is not in this
 * drawer.
 *
 * <p>A fiş and a drawer's history both draw a leg this way — the history twice, as a phone card and a
 * desk row — and three copies of the same four facts had already drifted apart in their classes.</p>
 *
 * <p><b>The shop's reasoning never reaches paper.</b> The standard and the cost carry
 * `data-print="hide"`: a receipt that prints "standart alış 10.374" beside a line taken at 10.000 hands
 * the customer a written record of the discount to argue from, and the shop's cost is not the
 * customer's business at all. Not a margin, so both stay on screen for whoever rang the sale.</p>
 *
 * <p>No box of its own (`contents`): each line is one of its parent's own rows, spaced by the
 * parent's gap.</p>
 *
 * <p><b>Beside {@link LegRow}, not in `@shared/ui`.</b> `app.ts` imports that barrel eagerly, and a
 * component re-exported there lands in the initial chunk with its whole closure: measured, this one
 * took `primeng/tag` with it and added 0,9 kB to every cold page load for two lazy screens. Here it
 * travels only with the screens that draw legs.</p>
 */
@Component({
  selector: 'app-leg-notes',
  imports: [EarningPipe, SettlementPipe, Tag],
  host: { class: 'contents' },
  template: `
    @let row = leg();

    @for (note of row.cardNotes; track note) {
      <p class="text-muted-color text-sm tabular-nums">{{ note }}</p>
    }

    @if (row.standardNote) {
      <p data-print="hide" class="text-muted-color text-sm tabular-nums">{{ row.standardNote }}</p>
    }

    <!-- A fixed-cost piece, in the currency it was bought in. The profit is the one figure on the leg
         that carries a colour: it is a verdict. -->
    @if (row.fixedCost; as cost) {
      <p data-print="hide" class="text-muted-color text-sm tabular-nums">
        {{ t('sale.fixedCost.cost') }} {{ cost.cost | settlement: cost.currency }} ·
        {{ t('sale.fixedCost.sale') }} {{ cost.sale | settlement: cost.currency }} ·
        {{ t('sale.fixedCost.profit') }}
        <span class="font-medium whitespace-nowrap" [class]="signTone(cost.profit)">
          {{ cost.profit | earning: cost.currency }}
        </span>
      </p>
    }

    <!-- A leg that never touched this drawer says where it is instead: the shelf, the bank account a
         card landed in, the customer's account. -->
    @if (row.place && showPlace()) {
      <p-tag
        [value]="row.place"
        icon="pi pi-map-marker"
        severity="secondary"
        [rounded]="true"
        class="mt-1 self-start"
      />
    }
  `,
})
export class LegNotes {
  protected readonly t = injectT();
  protected readonly signTone = signToneClass;

  readonly leg = input.required<LegRow>();

  /**
   * Whether the place tag is drawn here, under the lines. A host that wants it beside the leg's name
   * draws it itself and turns this off — the tag is the one note that is a pill, not a line.
   */
  readonly showPlace = input(true, { transform: booleanAttribute });
}
