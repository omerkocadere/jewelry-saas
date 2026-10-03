import { CurrencyPipe } from '@angular/common';
import { Component, input } from '@angular/core';
import type { InvoiceFiguresDto } from '@core/api/models';
import { injectT } from '@core/i18n';

/**
 * An invoice's money the way the invoice prints it: its lines, the VAT and the total — and, where a share
 * made the split, the share under them. The same block for the invoice issued and for the one a preview
 * figures, for an online order and for a fiş alike, so no screen shows a figure the PDF does not.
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
