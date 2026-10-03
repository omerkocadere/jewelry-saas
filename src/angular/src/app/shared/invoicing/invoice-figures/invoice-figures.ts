import { CurrencyPipe } from '@angular/common';
import { Component, input } from '@angular/core';
import type { InvoiceFiguresDto } from '@core/api/models';
import { injectT } from '@core/i18n';

/**
 * An invoice's money the way the invoice prints it: the gold line, the workmanship line, the VAT and
 * the total — and under them the share that made the split. The same block for the invoice issued and
 * for the one a preview figures, so the drawer never shows a figure the PDF does not.
 */
@Component({
  selector: 'app-invoice-figures',
  imports: [CurrencyPipe],
  templateUrl: './invoice-figures.html',
})
export class InvoiceFigures {
  protected readonly t = injectT();

  readonly figures = input.required<InvoiceFiguresDto>();
  readonly currency = input.required<string>();
}
