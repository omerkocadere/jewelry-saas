import { Component, computed, inject, input } from '@angular/core';
import type { DisplayCurrency } from '@core/api/models';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state';
import { LegNotes } from '@shared/legs/leg-notes';
import type { LegRow, LegSide } from '@shared/legs/leg-rows';
import { SettlementPipe } from '@shared/money';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';

/** One side of the fiş with what it adds up to, as both layouts draw it. */
interface Side {
  readonly key: LegSide;
  readonly heading: string;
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
  imports: [LegNotes, SettlementPipe, TableModule, Tag],
  templateUrl: './sale-legs.html',
})
export class SaleLegs {
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  readonly outgoing = input.required<readonly LegRow[]>();
  readonly incoming = input.required<readonly LegRow[]>();

  /** What each side adds up to — the figures the document stored: the items, and the tenders. */
  readonly outgoingTotal = input.required<number>();
  readonly incomingTotal = input.required<number>();
  readonly currency = input.required<DisplayCurrency>();

  protected readonly sides = computed<readonly Side[]>(() => [
    {
      key: 'out',
      heading: this.t('sale.outgoing'),
      icon: 'pi-arrow-up-right',
      rows: this.outgoing(),
      total: this.outgoingTotal(),
    },
    {
      key: 'in',
      heading: this.t('sale.incoming'),
      icon: 'pi-arrow-down-left',
      rows: this.incoming(),
      total: this.incomingTotal(),
    },
  ]);

  /** Both sides in one list, Çıkan first — what `p-table` groups on `direction`. */
  protected readonly rows = computed(() => [...this.outgoing(), ...this.incoming()]);

  /**
   * Whether any leg carries a has. A seller's payload has none, and a column of blanks beside the
   * money would only look like a figure was lost.
   */
  protected readonly showsFine = computed(() => this.rows().some((row) => row.fine));

  /** Whether any leg has a quantity. A column of blanks beside the money reads as a lost figure. */
  protected readonly showsQuantity = computed(() => this.rows().some((row) => row.quantity));

  protected side(key: LegSide): Side {
    return this.sides().find((side) => side.key === key)!;
  }
}
