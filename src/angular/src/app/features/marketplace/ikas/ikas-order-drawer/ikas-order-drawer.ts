import { CurrencyPipe, DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, model, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import type { IkasAddressDto, IkasInvoiceDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import {
  CLOSE_BUTTON_PROPS,
  DrawerScrollBlocker,
  FileDownloadHelper,
  injectModalHistory,
} from '@core/ui';
import { LoadError } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { Tag } from 'primeng/tag';
import { lastValueFrom } from 'rxjs';
import { ikasLabel, packageStatusTag, paymentStatusTag } from '../ikas-labels';
import { lineAmount } from '../ikas-order-lines';
import { ikasProblemMessage } from '../ikas-problem';

/**
 * One ikas order, read in full when it is opened — the list carries only what a card shows.
 *
 * <p><b>Invoices first.</b> The question this screen was built to answer is "has this order been
 * invoiced, and to whom": the invoices ikas has on record, then the billing address an invoice is
 * cut to. The parcel's address, the lines and the money follow.</p>
 *
 * <p>An empty invoice list is stated, not left blank — and stated honestly: it means ikas has no
 * invoice on record, not that none was cut. A shop whose accountant invoices elsewhere sees every
 * order that way until the invoice is written back to ikas.</p>
 */
@Component({
  selector: 'app-ikas-order-drawer',
  imports: [
    ButtonDirective,
    CurrencyPipe,
    DatePipe,
    DrawerModule,
    DrawerScrollBlocker,
    LoadError,
    NgTemplateOutlet,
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

  protected readonly order = computed(() =>
    this.orderResource.hasValue() ? this.orderResource.value() : undefined,
  );
  protected readonly loading = this.orderResource.isLoading;
  protected readonly failure = computed(() =>
    this.orderResource.error()
      ? ikasProblemMessage(this.orderResource.error(), this.t('marketplace.ikas.orderLoadFailed'))
      : null,
  );

  protected readonly packageTag = computed(() =>
    packageStatusTag(this.order()?.packageStatus ?? null, this.t),
  );
  protected readonly paymentTag = computed(() =>
    paymentStatusTag(this.order()?.paymentStatus ?? null, this.t),
  );

  protected readonly lineAmount = lineAmount;

  protected readonly label = (group: 'paymentMethod' | 'invoiceType', value: string) =>
    ikasLabel(group, value, this.t);

  /** Which invoice is on its way down, so its button spins and a second tap cannot fetch it twice. */
  protected readonly downloading = signal<string | null>(null);

  protected retry(): void {
    this.orderResource.reload();
  }

  protected setOpen(open: boolean): void {
    if (!open) this.orderId.set(null);
  }

  protected async download(invoice: IkasInvoiceDto): Promise<void> {
    const orderId = this.orderId();
    if (!orderId || this.downloading()) return;

    this.downloading.set(invoice.id);
    try {
      const blob = await lastValueFrom(this.api.downloadIkasInvoice(orderId, invoice.id));
      this.fileDownload.saveAs(blob, `ikas-fatura-${invoice.invoiceNumber}.pdf`);
    } catch {
      // Reported by the global interceptor — the drawer has nothing to add to it.
    } finally {
      this.downloading.set(null);
    }
  }

  /** "Ad Soyad", or nothing — an address ikas has only a company for is not a person's. */
  protected personOf(address: IkasAddressDto): string {
    return [address.firstName, address.lastName].filter(Boolean).join(' ');
  }

  /** "Kadıköy / İstanbul / Türkiye" — whichever ikas has; a state only where there is no city. */
  protected placeOf(address: IkasAddressDto): string {
    return [address.district, address.city ?? address.state, address.country]
      .filter(Boolean)
      .join(' / ');
  }
}
