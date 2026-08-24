import { Component, input, output } from '@angular/core';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';

/**
 * One basket row, with every decision already made.
 *
 * <p>Whether a multiplication is worth printing, what a line is counted in, what it comes to — three
 * rules, and a template holding them would state each one twice, once per basket, and the two copies
 * would drift. The same shape `SaleDetail` renders the finished fiş with.</p>
 */
export interface BasketRow {
  /** Position in its basket — what "remove this row" means. */
  readonly index: number;
  readonly label: string;
  /** The substance under a tender's instrument — "Kart · Türk Lirası". Null on a sell-side row. */
  readonly sublabel: string | null;
  /** In the unit the row is counted in: "3 adet", "14,20 gr", "$100,00". */
  readonly quantity: string;
  /** The unit price, or null where there is no rate — a lira against a lira is 1. */
  readonly rate: string | null;
  readonly total: string;
  /** Only when a card was split, and only above one month. */
  readonly instalments: number | null;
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

  protected readonly t = injectT();
}
