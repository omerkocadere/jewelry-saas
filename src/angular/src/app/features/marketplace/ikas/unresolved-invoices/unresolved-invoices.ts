import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, input, output } from '@angular/core';
import type { UnresolvedOrderInvoiceDto } from '@core/api/models';
import { injectT } from '@core/i18n';

/**
 * The online orders left without an invoice — refused by PayFlex, or not invoiceable here — each with
 * why, newest first. A tap opens the order, where it is retried or marked as invoiced elsewhere.
 *
 * <p>From our own records, not ikas: ikas does not know our invoice failed, so its list could never be
 * filtered down to these.</p>
 */
@Component({
  selector: 'app-unresolved-invoices',
  imports: [CurrencyPipe, DatePipe],
  templateUrl: './unresolved-invoices.html',
})
export class UnresolvedInvoices {
  protected readonly t = injectT();

  readonly items = input.required<UnresolvedOrderInvoiceDto[]>();

  /** The order to open, by ikas's id. */
  readonly opened = output<string>();

  /** Why, in a few words: PayFlex's own for a refusal, ours for an order that cannot be invoiced here. */
  protected reason(item: UnresolvedOrderInvoiceDto): string {
    if (item.status === 'Failed') {
      return item.errorMessage
        ? this.t('marketplace.invoicing.unresolved.refusedBecause', { reason: item.errorMessage })
        : this.t('marketplace.invoicing.refused');
    }
    switch (item.errorCode) {
      case 'Invoicing.Order.UnsupportedCurrency':
        return this.t('marketplace.invoicing.unresolved.reason.currency');
      case 'Invoicing.Order.NothingToInvoice':
        return this.t('marketplace.invoicing.unresolved.reason.nothing');
      default:
        return this.t('marketplace.invoicing.unresolved.reason.other');
    }
  }
}
