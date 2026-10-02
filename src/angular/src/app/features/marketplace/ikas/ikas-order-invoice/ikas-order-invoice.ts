import { DatePipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import type { IkasOrderDetailDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { Tag } from 'primeng/tag';
import { invoicingModeTag, isNeverArrived, orderInvoiceTag, unissuableReason } from '../ikas-labels';
import { InvoiceFigures } from './invoice-figures/invoice-figures';
import { isUnresolved, type OrderInvoicing } from './order-invoicing';

/**
 * The order's invoice from KuyumSmart, inside the order drawer: what was issued and how far it has come,
 * or — for the owner, while there is none — what it would be.
 *
 * <p><b>The figures are the server's.</b> The split of the order's total into the gold line and the
 * workmanship line, and the VAT on it, come with the invoice or its preview, never figured here: the
 * invoice is a legal document and one rule, in one place, makes it.</p>
 *
 * <p>The button that issues it is not here but in the drawer's footer, where a phone keeps it in reach
 * under a long order. This section says what that button will do.</p>
 */
@Component({
  selector: 'app-ikas-order-invoice',
  imports: [ButtonDirective, DatePipe, InvoiceFigures, Message, Tag],
  templateUrl: './ikas-order-invoice.html',
})
export class IkasOrderInvoice {
  protected readonly t = injectT();

  readonly order = input.required<IkasOrderDetailDto>();
  readonly invoicing = input.required<OrderInvoicing>();

  protected readonly invoice = computed(() => this.invoicing().invoice());

  protected readonly statusTag = computed(() => orderInvoiceTag(this.invoice(), this.t));

  /** Where the invoice goes — or went. A real invoice needs no badge; a demo or a test one always says so. */
  protected readonly modeBadge = computed(() =>
    invoicingModeTag(this.invoice()?.mode ?? this.invoicing().preview()?.mode, this.t),
  );

  /** Ours was figured and sent from here — refused or not — so it has figures and a kind to show. */
  protected readonly figured = computed(() => {
    const status = this.invoice()?.status;
    return status !== undefined && status !== 'Unissuable' && status !== 'InvoicedElsewhere';
  });

  /** On its way at PayFlex: its number is still to come. */
  protected readonly sent = computed(() => {
    const status = this.invoice()?.status;
    return status === 'Pending' || status === 'Sent';
  });

  /** Ours left the order without an invoice: the owner retries it, or says it was invoiced elsewhere. */
  protected readonly canMarkElsewhere = computed(
    () => this.invoicing().isOwner() && isUnresolved(this.invoice()?.status),
  );

  /** Why an order cannot be invoiced here, as the sentence that says what to do about it. */
  protected readonly unissuableReason = computed(() => unissuableReason(this.invoice()?.errorCode));

  /** Not refused at all: PayFlex never received it, and nothing was issued. */
  protected readonly neverArrived = computed(() => isNeverArrived(this.invoice()?.errorCode));

  /** PayFlex is asked about an invoice it has not settled yet — never the demo's, which nobody holds. */
  protected readonly canRefresh = computed(
    () => this.invoicing().isOwner() && this.sent() && this.invoice()?.mode !== 'Simulation',
  );

  protected readonly hasFile = computed(() => {
    const status = this.invoice()?.status;
    return status === 'Issued' || status === 'Sent';
  });

  /** Anything at all to do with ours — the row of buttons is drawn only then. */
  protected readonly hasActions = computed(
    () =>
      this.hasFile() || !!this.invoice()?.viewUrl || this.canMarkElsewhere() || this.canRefresh(),
  );
}
