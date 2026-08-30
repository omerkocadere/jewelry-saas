import { Component, input, output } from '@angular/core';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';

/**
 * One basket row, with every decision already made.
 *
 * <p>Whether a multiplication is worth printing, what a line is counted in, what it comes to — three
 * rules, and a template holding them would state each one twice, once per basket, and the two copies
 * would drift.</p>
 */
export interface BasketRow {
  /** Position in its basket — what "remove this row" means. */
  readonly index: number;
  readonly label: string;
  /** The substance under a tender's instrument — "Kart · Türk Lirası". Null on a sell-side row. */
  readonly sublabel: string | null;
  /**
   * In the unit the row is counted in: "3 adet", "14,20 gr", "$100,00".
   *
   * <p><b>Null when it would only repeat the total.</b> A tender of lira on a lira fiş has no rate
   * against itself, so its quantity <i>is</i> the amount — and that is the commonest row at the
   * counter, which printed "₺772,00" one line above "₺772,00" for every cash, havale and card line
   * there was. The sub-line is for what the total does not already say.</p>
   */
  readonly quantity: string | null;
  /** The unit price, or null where there is no rate — a lira against a lira is 1. */
  readonly rate: string | null;
  /**
   * What this row settles of the fiş — on a card, the money that reached the shop.
   *
   * <p>Right of the name and on the same line as it, so a column of totals reads straight down: this
   * is what the basket header and "Kalan" are the sum of, and a column the rows do not add up to is
   * a column nobody can check.</p>
   */
  readonly total: string;
  /**
   * The card figure {@link total} is not — what the terminal was given. Null on every other row.
   *
   * <p>On its own line under the instalments, and not in the numeric column: the total is the one
   * number that has to line up down the basket, and a second figure beside it pushed the row's own
   * name down to 78 px of a 294 px phone. Not a third clause on the instalment line either — how the
   * run divides and what the terminal was given are two facts, and a dot between them reads as one
   * sentence that then wraps mid-figure.</p>
   */
  readonly cardNote: string | null;
  /**
   * The run and what each month of it costs — "6 taksit × ₺175,62". Null on a single charge.
   *
   * <p>Pre-formatted, and the two facts travel together on purpose: the count alone was already
   * here, and the monthly figure — the one the customer actually asks for — lived only inside the
   * dialog, so it vanished the moment the line was saved. A seller answering "ayda ne kadar?" had to
   * reopen the row to read it back.</p>
   */
  readonly instalments: string | null;
}

/**
 * The lines inside a basket — what is on it, and the way off each one.
 *
 * <p>Both baskets draw a row identically, and they have to: a jeweler reads them side by side on a
 * desk and flicks between them on a phone, so a line that is 2 px taller or truncates differently on
 * one side reads as a rendering fault. Written twice, the two copies were already the same 35 lines
 * character for character, which is a promise the templates could not keep on their own.</p>
 *
 * <p>The lines only — not the basket. The two headers, the barcode row and the empty message differ
 * on purpose, and folding those in would mean passing a scanner through a component that has no
 * business knowing about one.</p>
 */
@Component({
  selector: 'app-basket-lines',
  imports: [ButtonDirective],
  templateUrl: './basket-lines.html',
})
export class BasketLines {
  readonly rows = input.required<readonly BasketRow[]>();

  /** The row's index in its own basket — what the caller removes. */
  readonly removed = output<number>();

  /**
   * The row the seller wants to correct, by the same index.
   *
   * <p>What "edit" opens is the caller's business, not this component's: a scanned piece has a
   * price and nothing else to change, a coin line has a quantity and a karat, a card line has
   * instalments. Emitting the index and stopping there is what lets one row renderer serve all
   * three without learning what any of them are.</p>
   */
  readonly edited = output<number>();

  protected readonly t = injectT();
}
