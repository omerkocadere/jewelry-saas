import { CurrencyPipe, DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, linkedSignal, model, output } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import type { IkasInvoiceDto, IkasOrderDetailDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { NavigationStore } from '@core/state';
import {
  CLOSE_BUTTON_PROPS,
  DrawerScrollBlocker,
  FileDownloadHelper,
  injectModalHistory,
} from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { invoiceTag } from '@shared/invoicing/invoice-labels';
import { PhonePipe } from '@shared/phone';
import { LoadError } from '@shared/ui';
import { createBusyTracker } from '@shared/utils/busy-tracker';
import { ButtonDirective } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { lastValueFrom } from 'rxjs';
import { personOf, placeOf, sameAddress } from '../ikas-address';
import { ikasLabel, orderTags } from '../ikas-labels';
import { IkasOrderInvoice } from '../ikas-order-invoice/ikas-order-invoice';
import { injectOrderInvoicing } from '../ikas-order-invoice/order-invoicing';
import { lineAmount } from '../ikas-order-lines';

/** An order whose invoice from KuyumSmart the drawer just moved — issued, refused, asked after. */
export interface OrderInvoiceMove {
  readonly orderId: string;
  /** The order as read again after the move — or null when it could not be, and the list must ask for itself. */
  readonly order: IkasOrderDetailDto | null;
}

/**
 * One ikas order, read in full when it is opened — the list carries only what a card shows.
 *
 * <p><b>Read whole, without scrolling, on a desk.</b> A wide panel in bands: the summary — the parcel,
 * the payment and, first among them, whether ikas has an invoice — then the customer and the two
 * addresses side by side, the lines as a table, and the invoices beside the money. A phone stacks the
 * same bands, the money straight after the lines it adds up.</p>
 *
 * <p>An empty invoice list is stated, not left blank — and stated honestly: it means ikas has no
 * invoice on record, not that none was cut. A tenant whose accountant invoices elsewhere sees every
 * order that way until the invoice is written back to ikas.</p>
 *
 * <p><b>The invoice from KuyumSmart comes right after the summary</b> — the question the screen is
 * opened for — and the button that issues it sits in the drawer's footer, which a phone keeps on screen
 * however long the order runs.</p>
 */
@Component({
  selector: 'app-ikas-order-drawer',
  imports: [
    ButtonDirective,
    CurrencyPipe,
    DatePipe,
    DrawerModule,
    DrawerScrollBlocker,
    IkasOrderInvoice,
    LoadError,
    NgTemplateOutlet,
    PhonePipe,
    TableModule,
    Tag,
  ],
  templateUrl: './ikas-order-drawer.html',
})
export class IkasOrderDrawer {
  private readonly api = inject(MarketplaceIkasService);
  private readonly fileDownload = inject(FileDownloadHelper);
  protected readonly t = injectT();
  protected readonly closeButtonProps = CLOSE_BUTTON_PROPS;

  /** The order on screen; null closes the drawer. */
  readonly orderId = model<string | null>(null);

  /**
   * The server answered a command on the order's invoice — issued, refused, asked after, held, marked, answered for.
   * Said the moment it answers: what we record moved then, so a list read from our own records (Kesilemeyenler,
   * İptal / İade, their counts) may ask again at once, without waiting for ikas to be read.
   */
  readonly recorded = output<void>();

  /**
   * The order as read again from ikas after its invoice moved — what the Siparişler row is redrawn from, which our
   * records alone cannot give it (see {@link readAgain}).
   */
  readonly changed = output<OrderInvoiceMove>();

  protected readonly isOpen = computed(() => this.orderId() !== null);

  constructor() {
    // Back closes the order instead of leaving the list — the rule every modal here follows.
    injectModalHistory(this.isOpen, () => {
      this.orderId.set(null);
      return true;
    });
  }

  /**
   * Suppressed: the drawer draws its own failure with a retry, and a toast on top would say it twice.
   */
  private readonly orderResource = rxResource({
    params: () => this.orderId() ?? undefined,
    stream: ({ params }) => this.api.getIkasOrder(params, suppressErrors()),
  });

  protected readonly order = valueOr(this.orderResource, undefined);
  protected readonly loading = this.orderResource.isLoading;
  protected readonly failure = computed(() =>
    this.orderResource.error()
      ? problemMessage(this.orderResource.error(), this.t('marketplace.ikas.orderLoadFailed'))
      : null,
  );

  /** Our invoice for the order: the preview, the issue, and what PayFlex says after. */
  protected readonly invoicing = injectOrderInvoicing(this.order, () => {
    this.recorded.emit();
    void this.readAgain();
  });

  /**
   * Reads the order again after its invoice moved, and hands the list what it now says. The list cannot ask
   * for the one row itself: a phone's list is pages 1..N, and asking again for the last of them neither
   * reaches the row on an earlier page nor refreshes the rows it already holds.
   *
   * <p>Awaited like the command it finishes, not the resource's `reload()`: closing the drawer sets the
   * resource's params to `undefined`, which drops a reload in flight — and the list would never hear that
   * the invoice moved.</p>
   */
  private async readAgain(): Promise<void> {
    const orderId = this.orderId();
    if (!orderId) return;

    try {
      const order = await lastValueFrom(this.api.getIkasOrder(orderId, suppressErrors()));
      if (this.orderId() === orderId) this.orderResource.set(order);
      this.changed.emit({ orderId, order });
    } catch {
      // The drawer draws its own failure, with its retry; the list asks for itself.
      if (this.orderId() === orderId) this.orderResource.reload();
      this.changed.emit({ orderId, order: null });
    }
  }

  /** Our invoice's state, for the summary — where ikas records none. */
  protected readonly ourInvoiceTag = computed(() => invoiceTag(this.invoicing.invoice(), this.t));

  /** The order's states, reconciled the way the list draws them — a cancelled order is cancelled here too. */
  protected readonly tags = computed(() => {
    const order = this.order();
    return order ? orderTags(order, this.t) : null;
  });

  /**
   * ikas's VAT, folded away and folded again for every order: its flat rate on the whole price is never the
   * jeweler's VAT, and open beside the invoice's it reads as a contradiction. There for whoever looks.
   */
  protected readonly ikasVatOpen = linkedSignal({ source: this.orderId, computation: () => false });

  /** Shipping, then the order's discounts and interest — what takes the subtotal to the total, in that order. */
  protected readonly charges = computed(() => {
    const order = this.order();
    return order ? [...order.shippingLines, ...order.adjustments] : [];
  });

  protected readonly shipsToBillingAddress = computed(() =>
    sameAddress(this.order()?.billingAddress, this.order()?.shippingAddress),
  );

  /** The lines as two-line items on a phone, a table from 768 px — the list's own breakpoint. */
  protected readonly isMobile = inject(NavigationStore).isMobile;

  protected readonly lineAmount = lineAmount;

  protected readonly label = (group: 'paymentMethod' | 'invoiceType', value: string) =>
    ikasLabel(group, value, this.t);

  /** Which invoice is on its way down, so its button spins and a second tap cannot fetch it twice. */
  protected readonly downloads = createBusyTracker<string>();

  protected retry(): void {
    this.orderResource.reload();
  }

  protected setOpen(open: boolean): void {
    if (!open) this.orderId.set(null);
  }

  protected async download(invoice: IkasInvoiceDto): Promise<void> {
    const orderId = this.orderId();
    if (!orderId) return;

    await this.downloads.run(invoice.id, async () => {
      try {
        const blob = await lastValueFrom(this.api.downloadIkasInvoice(orderId, invoice.id));
        this.fileDownload.saveAs(blob, `ikas-fatura-${invoice.invoiceNumber}.pdf`);
      } catch {
        // Reported by the global interceptor — the drawer has nothing to add to it.
      }
    });
  }

  protected readonly personOf = personOf;
  protected readonly placeOf = placeOf;
}
