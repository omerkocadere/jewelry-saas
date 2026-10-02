import { computed, inject, signal, type Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import type {
  IkasOrderDetailDto,
  OrderInvoicePreviewDto,
  OrderInvoiceStateDto,
  OrderInvoiceStatus,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, FileDownloadHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { finalize, lastValueFrom } from 'rxjs';

/** Our invoice left the order without one — PayFlex refused it, or it cannot be invoiced here. */
export function isUnresolved(status: OrderInvoiceStatus | undefined): boolean {
  return status === 'Failed' || status === 'Unissuable';
}

/** Everything the order drawer shows and does about the order's invoice from KuyumSmart. */
export interface OrderInvoicing {
  /** Only the owner issues, asks after or retries an invoice; everyone reads it. */
  readonly isOwner: Signal<boolean>;
  /** Our invoice for the order in the shop's current mode, or null. */
  readonly invoice: Signal<OrderInvoiceStateDto | null>;
  /** The invoice the order would get — figured by the server, not issued. */
  readonly preview: Signal<OrderInvoicePreviewDto | undefined>;
  readonly previewLoading: Signal<boolean>;
  /** Why the order gets no invoice: cancelled, invoiced in ikas, settings unfinished — the server's words. */
  readonly previewRefusal: Signal<string | null>;
  /** The button may be offered: the owner, an order with no invoice anywhere (or ours refused), a preview in hand. */
  readonly canIssue: Signal<boolean>;
  readonly refreshing: Signal<boolean>;
  readonly downloading: Signal<boolean>;
  issue(): void;
  refresh(): Promise<void>;
  download(): Promise<void>;
  /** The owner invoiced the order elsewhere: off the list of orders left without an invoice, for good. */
  markInvoicedElsewhere(): void;
}

/**
 * The order's invoice from KuyumSmart, as the drawer works it: the preview while there is none, the issue
 * behind a confirm, then asking PayFlex after it and fetching its PDF.
 *
 * <p>An `inject…` function rather than a service: it lives exactly as long as the drawer that calls it,
 * reads the drawer's own order, and is shared by the drawer's footer (the button a phone keeps in reach)
 * and the section in its content.</p>
 *
 * <p><b>Whatever the issue's outcome, the order is read again.</b> A refusal from PayFlex is kept on the
 * invoice — the toast says it once, and the drawer then shows it with the way to try again.</p>
 *
 * @param changed Reads the order again, and tells the list its invoice moved.
 */
export function injectOrderInvoicing(
  order: Signal<IkasOrderDetailDto | undefined>,
  changed: () => void,
): OrderInvoicing {
  const api = inject(MarketplaceIkasService);
  const confirm = inject(ConfirmDialogHelper);
  const fileDownload = inject(FileDownloadHelper);
  const t = injectT();
  const isOwner = inject(SessionStore).isTenantAdmin;

  const invoice = computed(() => order()?.invoice ?? null);

  /** An invoice could still be issued here — ikas has none, and ours is absent or was refused. */
  const issuable = computed(() => {
    const current = order();
    const ours = invoice();
    return (
      isOwner() && !!current && current.invoices.length === 0 && (!ours || isUnresolved(ours.status))
    );
  });

  // Suppressed: a refusal is an answer the section shows in place of the figures, not a fault to toast.
  const previewResource = rxResource({
    params: () => (issuable() ? order()?.id : undefined),
    stream: ({ params }) => api.previewIkasOrderInvoice(params, suppressErrors()),
  });

  const preview = valueOr(previewResource, undefined);
  const previewRefusal = computed(() =>
    previewResource.error()
      ? problemMessage(previewResource.error(), t('marketplace.invoicing.previewFailed'))
      : null,
  );

  const refreshing = signal(false);
  const downloading = signal(false);

  return {
    isOwner,
    invoice,
    preview,
    previewLoading: previewResource.isLoading,
    previewRefusal,
    canIssue: computed(() => issuable() && previewResource.hasValue()),
    refreshing: refreshing.asReadonly(),
    downloading: downloading.asReadonly(),

    issue(): void {
      const current = order();
      const mode = preview()?.mode;
      if (!current || !mode) return;

      confirm.confirmAction(
        () => api.issueIkasOrderInvoice(current.id).pipe(finalize(changed)),
        {
          header: t('marketplace.invoicing.issue.title', { number: current.orderNumber }),
          message: t(`marketplace.invoicing.issue.message.${mode}`),
          successMessage: t(`marketplace.invoicing.issue.success.${mode}`),
          severity: mode === 'PayFlexLive' ? 'warn' : 'info',
          acceptLabel: t('marketplace.invoicing.issue.button'),
          acceptIcon: 'pi pi-file-plus',
        },
      );
    },

    async refresh(): Promise<void> {
      const current = order();
      if (!current || refreshing()) return;

      refreshing.set(true);
      try {
        await lastValueFrom(api.refreshIkasOrderInvoice(current.id));
        changed();
      } catch {
        // Reported by the global interceptor — PayFlex not answering is its toast, not ours.
      } finally {
        refreshing.set(false);
      }
    },

    markInvoicedElsewhere(): void {
      const current = order();
      if (!current || !isUnresolved(invoice()?.status)) return;

      confirm.confirmAction(
        () => api.markIkasOrderInvoicedElsewhere(current.id).pipe(finalize(changed)),
        {
          header: t('marketplace.invoicing.elsewhere.title', { number: current.orderNumber }),
          message: t('marketplace.invoicing.elsewhere.message'),
          successMessage: t('marketplace.invoicing.elsewhere.done'),
          severity: 'info',
          acceptLabel: t('marketplace.invoicing.elsewhere.button'),
          acceptIcon: 'pi pi-check-square',
        },
      );
    },

    async download(): Promise<void> {
      const current = order();
      const ours = invoice();
      if (!current || !ours || downloading()) return;

      downloading.set(true);
      try {
        const blob = await lastValueFrom(api.downloadIkasOrderInvoice(current.id));
        fileDownload.saveAs(blob, `fatura-${ours.invoiceNumber ?? current.orderNumber}.pdf`);
      } catch {
        // Reported by the global interceptor.
      } finally {
        downloading.set(false);
      }
    },
  };
}
