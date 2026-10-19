import { CurrencyPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import type { InvoiceFiguresDto, InvoiceLineDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { TableModule } from 'primeng/table';

/**
 * An invoice's money the way the invoice prints it: a `p-table` with a row per line — its rate, its amount
 * without VAT, its VAT and what it comes to — and the totals under them. Where a share made the split, the
 * share is named on the workmanship line it split.
 *
 * <p>The same block for the invoice issued and for the one a preview figures, for an online order and for a
 * fiş alike, so no screen shows a figure the PDF does not.</p>
 */
@Component({
  selector: 'app-invoice-figures',
  imports: [CurrencyPipe, TableModule],
  templateUrl: './invoice-figures.html',
})
export class InvoiceFigures {
  protected readonly t = injectT();

  readonly figures = input.required<InvoiceFiguresDto>();
  readonly currency = input.required<string>();

  /** The lines' amounts together, VAT left out: what the total is once the VAT is taken from it. */
  protected readonly net = computed(() => this.figures().total - this.figures().vat);

  protected gross(line: InvoiceLineDto): number {
    return line.amount + line.vat;
  }
}
