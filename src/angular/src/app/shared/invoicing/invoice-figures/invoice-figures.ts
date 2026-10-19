import { CurrencyPipe } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { InvoiceFiguresDto, InvoiceLineDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { TableModule } from 'primeng/table';
import { figureRows } from '../invoice-labels';

/**
 * An invoice's money the way the invoice prints it: a `p-table` with a row per line — its rate, its amount
 * without VAT, its VAT and what it comes to — and the totals under them. Where a share made the split, the
 * share is named on the workmanship line it split.
 *
 * <p>The same block for the invoice issued and for the one a preview figures, for an online order and for a
 * fiş alike. Every figure is the server's or the sum of two of them — a line's amount and its VAT, the total
 * less its VAT — so none is worked out here from anything the invoice does not carry.</p>
 *
 * <p><b>The money columns are as wide as the biggest sale needs</b> — a counter sells gold in seven figures —
 * and the table is a container of its own: where it has no room for all five columns (a phone, a dialog) only
 * what the invoice comes to keeps a column and the rest sits under the name, so a long product name keeps room
 * to break at a word.</p>
 */
@Component({
  selector: 'app-invoice-figures',
  imports: [CurrencyPipe, TableModule],
  templateUrl: './invoice-figures.html',
})
export class InvoiceFigures {
  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);

  readonly figures = input.required<InvoiceFiguresDto>();
  readonly currency = input.required<string>();

  /** The rows, worded once per invoice (and per language) rather than at every change detection. */
  protected readonly rows = computed(() => figureRows(this.figures(), this.t, this.locale));

  /**
   * The invoice without its VAT: the figure the PDF prints as the amount without VAT, which the server defines as
   * the total less the VAT (`InvoicePlan.TaxExclusive`) — not a sum the screen makes of its own rows.
   */
  protected readonly net = computed(() => this.figures().total - this.figures().vat);

  protected gross(line: InvoiceLineDto): number {
    return line.amount + line.vat;
  }
}
