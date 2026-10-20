import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { IkasOrderDetailDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM } from '@shared/forms';
import { InvoiceFigures } from '@shared/invoicing/invoice-figures/invoice-figures';
import {
  invoicingModeTag,
  isUnresolved,
  mayBeIssued,
  needsNoInvoice,
} from '@shared/invoicing/invoice-labels';
import { InvoiceState } from '@shared/invoicing/invoice-state/invoice-state';
import { ORDER_LABOR_SHARE } from '@shared/invoicing/labor-share';
import { LaborShareWarning } from '@shared/invoicing/labor-share-warning/labor-share-warning';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Tag } from 'primeng/tag';
import type { OrderInvoicing } from './order-invoicing';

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
  imports: [
    ButtonDirective,
    FloatLabel,
    InputNumber,
    InvoiceFigures,
    InvoiceState,
    LaborShareWarning,
    Message,
    SIGNAL_FORM,
    Tag,
  ],
  templateUrl: './ikas-order-invoice.html',
})
export class IkasOrderInvoice {
  protected readonly t = injectT();
  protected readonly locale = inject(LOCALE_ID);
  protected readonly orderShare = ORDER_LABOR_SHARE;

  readonly order = input.required<IkasOrderDetailDto>();
  readonly invoicing = input.required<OrderInvoicing>();

  protected readonly invoice = computed(() => this.invoicing().invoice());

  /** Where the invoice goes — or went. A real invoice needs no badge; a demo or a test one always says so. */
  protected readonly modeBadge = computed(() =>
    invoicingModeTag(this.invoice()?.mode ?? this.invoicing().preview()?.mode, this.t),
  );

  /**
   * Ours left the order without an invoice: the owner retries it, or says it was invoiced elsewhere — unless ikas
   * closed the whole order, which then needs no invoice from anywhere.
   */
  protected readonly canMarkElsewhere = computed(
    () =>
      this.invoicing().isOwner() &&
      mayBeIssued(this.invoice()?.status) &&
      !needsNoInvoice(this.invoice()),
  );

  /**
   * Refused or unissuable: the owner may stop it being asked after, for now. A held order is already so, and one
   * ikas closed in full is off the list without it.
   */
  protected readonly canDefer = computed(
    () =>
      this.invoicing().isOwner() &&
      isUnresolved(this.invoice()?.status) &&
      !needsNoInvoice(this.invoice()),
  );

  /** The order was cancelled or refunded in ikas after its invoice was issued: the owner says when it is dealt with. */
  protected readonly canHandleClosure = computed(
    () => this.invoicing().isOwner() && !!this.invoice()?.closureOpen,
  );

  /** Any button of the order's own for the invoice card's row of actions. */
  protected readonly hasExtraActions = computed(
    () =>
      this.canMarkElsewhere() ||
      this.canDefer() ||
      this.canHandleClosure() ||
      this.canUndoElsewhere(),
  );

  /**
   * Said to be invoiced elsewhere: the owner may take that back, should it have been a mistake — not once ikas
   * records an invoice on the order, which says it was invoiced (the server refuses it too).
   */
  protected readonly canUndoElsewhere = computed(
    () =>
      this.invoicing().isOwner() &&
      this.invoice()?.status === 'InvoicedElsewhere' &&
      this.order().invoices.length === 0,
  );
}
