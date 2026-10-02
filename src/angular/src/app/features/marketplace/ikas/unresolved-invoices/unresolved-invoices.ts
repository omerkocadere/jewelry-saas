import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, inject, output } from '@angular/core';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type {
  GetUnresolvedOrderInvoicesParams,
  UnresolvedOrderInvoiceDto,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { InfiniteScroll, TableState } from '@core/ui';
import { EmptyState, InfiniteScrollFooter, LoadError } from '@shared/ui';
import { isNeverArrived, unissuableReason } from '../ikas-labels';

/**
 * The online orders left without an invoice — refused by PayFlex, or not invoiceable here — each with
 * why, newest first. A tap opens the order, where it is retried or marked as invoiced elsewhere.
 *
 * <p>From our own records, not ikas: ikas does not know our invoice failed, so its list could never be
 * filtered down to these.</p>
 *
 * <p><b>Its own pages, scrolled on a phone and a desk alike:</b> one column of rows the owner works
 * through from the newest, never a page cut short at whatever the server serves at once. A list that
 * cannot be read says so, with its retry — never "nothing went wrong".</p>
 */
@Component({
  selector: 'app-unresolved-invoices',
  imports: [CurrencyPipe, DatePipe, EmptyState, InfiniteScroll, InfiniteScrollFooter, LoadError],
  providers: [TableState],
  templateUrl: './unresolved-invoices.html',
})
export class UnresolvedInvoices {
  private readonly api = inject(MarketplaceInvoicingService);
  protected readonly list = inject(TableState<UnresolvedOrderInvoiceDto>);
  protected readonly t = injectT();

  /** The order to open, by ikas's id. */
  readonly opened = output<string>();

  constructor() {
    this.list
      .withInfiniteScroll()
      .withPageSize(25)
      .connectSource({
        params: (_, page): GetUnresolvedOrderInvoicesParams => page,
        // Suppressed: the list draws its own failure — a load error with a retry.
        fetch: (params) => this.api.getUnresolvedOrderInvoices(params, suppressErrors()),
      });
  }

  /** The first page failed: the whole list is the error. A later one keeps its rows, its retry below them. */
  protected readonly failure = computed(() =>
    this.list.status() === 'error' && !this.list.loadMoreError()
      ? problemMessage(this.list.error(), this.t('marketplace.invoicing.unresolved.loadFailed'))
      : null,
  );

  /** Asked again from the newest — an invoice moved in the drawer, and the list moved with it. */
  reload(): void {
    this.list.reload();
  }

  /**
   * Why, in a few words: PayFlex's own for a refusal; ours for an attempt PayFlex never received, and for
   * an order that cannot be invoiced here.
   */
  protected reason(item: UnresolvedOrderInvoiceDto): string {
    if (item.status === 'Failed') {
      if (isNeverArrived(item.errorCode)) return this.t('marketplace.invoicing.unresolved.reason.neverArrived');
      return item.errorMessage
        ? this.t('marketplace.invoicing.unresolved.refusedBecause', { reason: item.errorMessage })
        : this.t('marketplace.invoicing.refused');
    }
    return this.t(`marketplace.invoicing.unresolved.reason.${unissuableReason(item.errorCode)}`);
  }
}
