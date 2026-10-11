import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import type { DisplayCurrency } from '@core/api/models';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state';
import { LegCode } from '@shared/legs/leg-code';
import { LegNotes } from '@shared/legs/leg-notes';
import { LegPlace } from '@shared/legs/leg-place';
import type { LegRow, LegSide } from '@shared/legs/leg-rows';
import { SettlementPipe } from '@shared/money';
import { TableModule } from 'primeng/table';
import { DIRECTION_ICON } from '../../shared/basket-tone';

/** One side of the fiş with what it adds up to, as both layouts draw it. */
interface Side {
  readonly key: LegSide;
  readonly heading: string;
  /** Which way the side's legs went, as the till's own arrow — the whole class, `pi` included. */
  readonly icon: string;
  readonly rows: readonly LegRow[];
  readonly total: number;
}

/**
 * What moved across the counter — Çıkan, then Giren — each leg with its code, its money and, for a
 * reader the server let see it, the has it carried, and each side's total at the foot.
 *
 * <p><b>Two sides, never one list.</b> A jeweler reads a fiş as two columns: Çıkan and Giren. What the
 * fiş earned is not a figure of either — it is the has of one less the has of the other — so it is
 * stated apart from both, by {@link SaleEarnings}.</p>
 *
 * <p><b>A table from the desk up, a list on a phone.</b> On a wide screen every fact gets a column of
 * its own, ruled like the cari ledger, so the name is never a screen's width away from its figure, and
 * each side's total closes the table. A phone has no room for five
 * columns, so it gets the two sides stacked, the money and the has in a fixed column on the right.</p>
 *
 * <p>Presentational: the rows arrive with every decision made (`toLegRows`), and a figure the server
 * withheld is simply not on the row. Nothing here asks who is looking.</p>
 */
@Component({
  selector: 'app-sale-legs',
  imports: [LegCode, LegNotes, LegPlace, NgTemplateOutlet, SettlementPipe, TableModule],
  templateUrl: './sale-legs.html',
})
export class SaleLegs {
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  /** Every leg of the fiş, whichever way it went: which side each is on is this component's to say. */
  readonly legs = input.required<readonly LegRow[]>();

  /** What each side adds up to — the figures the document stored: the items, and the tenders. */
  readonly outgoingTotal = input.required<number>();
  readonly incomingTotal = input.required<number>();
  readonly currency = input.required<DisplayCurrency>();

  /** The two sides by the way a leg went. */
  private readonly bySide = computed<Readonly<Record<LegSide, Side>>>(() => {
    const legs = this.legs();

    return {
      out: {
        key: 'out',
        heading: this.t('sale.outgoing'),
        icon: DIRECTION_ICON.out,
        rows: legs.filter((leg) => leg.direction === 'out'),
        total: this.outgoingTotal(),
      },
      in: {
        key: 'in',
        heading: this.t('sale.incoming'),
        icon: DIRECTION_ICON.in,
        rows: legs.filter((leg) => leg.direction === 'in'),
        total: this.incomingTotal(),
      },
    };
  });

  /** Çıkan, then Giren — the order a jeweler reads a fiş in. */
  protected readonly sides = computed<readonly Side[]>(() => [this.bySide().out, this.bySide().in]);

  /** Both sides in one list, Çıkan first — the desk table's rows. */
  protected readonly rows = computed(() => this.sides().flatMap((side) => side.rows));

  /**
   * Whether any leg carries a has. A seller's payload has none, and a column of blanks beside the
   * money would only look like a figure was lost.
   */
  protected readonly showsFine = computed(() => this.rows().some((row) => row.fine));

  /** Whether any leg has a quantity. A column of blanks beside the money reads as a lost figure. */
  protected readonly showsQuantity = computed(() => this.rows().some((row) => row.quantity));

  /**
   * The side a leg is on. A method and not an index in the template: `p-table` hands its body a
   * row with no type, and this is where it gets one back.
   */
  protected sideOf(row: LegRow): Side {
    return this.bySide()[row.direction];
  }
}
