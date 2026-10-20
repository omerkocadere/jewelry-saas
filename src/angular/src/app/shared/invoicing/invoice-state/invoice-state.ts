import { DatePipe } from '@angular/common';
import { booleanAttribute, Component, computed, input, output } from '@angular/core';
import type { InvoiceStateDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { Tag } from 'primeng/tag';
import { InvoiceFigures } from '../invoice-figures/invoice-figures';
import {
  closureWhat,
  invoiceKindText,
  invoiceTag,
  isFigured,
  isNeverArrived,
  isPartlyClosed,
  needsNoInvoice,
  unissuableReason,
} from '../invoice-labels';

/**
 * An invoice KuyumSmart issued, as a card: its number, how far it has come, the figures it carries, what
 * went wrong if anything did, and what can be done with it. One card for an online order's invoice and
 * for a fiş's — the invoice is the same thing whichever was sold.
 *
 * <p>It holds no request of its own: asking PayFlex after it and fetching its PDF are the caller's, said
 * through {@link refresh} and {@link download}, because only the caller knows which sale the invoice is
 * of. A caller with an action of its own — an order "invoiced elsewhere" — projects its button and says so
 * with {@link extraActions}.</p>
 */
@Component({
  selector: 'app-invoice-state',
  imports: [ButtonDirective, DatePipe, InvoiceFigures, Message, Tag],
  templateUrl: './invoice-state.html',
})
export class InvoiceState {
  protected readonly t = injectT();

  readonly invoice = input.required<InvoiceStateDto>();
  readonly currency = input.required<string>();

  /**
   * What to do about a refusal, in the caller's words: an order is put right in ikas, a fiş on its
   * customer's card.
   */
  readonly failedHelp = input.required<string>();

  /**
   * The reader may ask PayFlex after the invoice — whoever issues it — and is told when ikas cancelled or
   * refunded the order it was issued for.
   */
  readonly canAct = input(false, { transform: booleanAttribute });
  readonly refreshing = input(false);
  readonly downloading = input(false);

  /** The caller projects a button of its own into the row of actions. */
  readonly extraActions = input(false);

  readonly refresh = output<void>();
  readonly download = output<void>();

  protected readonly statusTag = computed(() => invoiceTag(this.invoice(), this.t));

  /** It was figured and sent from here — refused or not — so it has figures and a kind to show. */
  protected readonly figured = computed(() =>
    isFigured(this.invoice().status, this.invoice().figures.lines.length > 0),
  );

  /** e-Arşiv or e-Fatura, by the rule every list names it by; null for a sale never sent from here. */
  protected readonly kind = computed(() => invoiceKindText(this.invoice(), this.t));

  /**
   * ikas cancelled or refunded the order after this invoice was issued, and the owner has not yet said it is
   * dealt with. Only the one who issues is told: the caller projects the button that clears it.
   *
   * <p>Worded for the invoice's own mode. Only a live one stands at GİB and may want a document the accountant
   * names; a demo or test one never reached GİB, and its owner is told there is nothing to do.</p>
   */
  protected readonly closureWarning = computed(() => {
    const invoice = this.invoice();
    return this.canAct() && invoice.closureOpen && invoice.closure
      ? this.t(`invoicing.closure.warning.${invoice.mode}`, {
          what: closureWhat(invoice.closure, this.t),
        })
      : null;
  });

  /**
   * ikas closed the whole order and it has no invoice: none is needed, and the card says so in place of how to
   * put a refusal right or why it could not be invoiced.
   */
  protected readonly noInvoiceNeeded = computed(() => {
    const invoice = this.invoice();
    return needsNoInvoice(invoice) ? closureWhat(invoice.closure, this.t) : null;
  });

  /**
   * ikas closed part of the order and it has no invoice: the rest is invoiced elsewhere, never from here, so the card
   * says that in place of a refusal's "fix it in ikas and try again" — no retry could work. The closure is named when
   * the check has recorded one; a row the automatic run refused for it says the same without the kind.
   */
  protected readonly partlyClosedHelp = computed(() => {
    const invoice = this.invoice();
    return isPartlyClosed(invoice)
      ? this.t('invoicing.help.partlyClosed', { what: closureWhat(invoice.closure, this.t) })
      : null;
  });

  /** On its way at PayFlex: its number is still to come. */
  protected readonly sent = computed(() => {
    const status = this.invoice().status;
    return status === 'Pending' || status === 'Sent';
  });

  /**
   * What the card explains the row by: its status — or, for one held for now, what it was held as. The hold keeps
   * the refusal or the reason on the row, and the owner deciding whether to issue it by hand needs it.
   */
  protected readonly explainedAs = computed(() => {
    const status = this.invoice().status;
    if (status !== 'Deferred') return status;
    return this.figured() ? 'Failed' : 'Unissuable';
  });

  /** Why a sale cannot be invoiced here, as the sentence that says what to do about it. */
  protected readonly unissuableReason = computed(() => unissuableReason(this.invoice().errorCode));

  /** Not refused at all: PayFlex never received it, and nothing was issued. */
  protected readonly neverArrived = computed(() => isNeverArrived(this.invoice().errorCode));

  /**
   * An invoice not settled yet is asked after. The demo's too: nobody holds it, but one left pending is a
   * request that died between the claim and the number, and asking is what finishes it.
   */
  protected readonly canRefresh = computed(() => this.canAct() && this.sent());

  /** What a pending invoice is waiting for: PayFlex's answer — or, the demo's, only to be asked after. */
  protected readonly pendingHint = computed(() =>
    this.invoice().mode === 'Simulation' ? 'invoicing.pendingHintDemo' : 'invoicing.pendingHint',
  );

  protected readonly hasFile = computed(() => {
    const status = this.invoice().status;
    return status === 'Issued' || status === 'Sent';
  });

  /** Anything at all to do with it — the row of buttons is drawn only then. */
  protected readonly hasActions = computed(
    () => this.hasFile() || !!this.invoice().viewUrl || this.extraActions() || this.canRefresh(),
  );
}
