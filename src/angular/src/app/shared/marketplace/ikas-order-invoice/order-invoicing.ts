import { computed, debounced, inject, linkedSignal, signal, type Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, type FieldTree } from '@angular/forms/signals';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import type {
  IkasOrderDetailDto,
  InvoiceStateDto,
  InvoiceStatus,
  InvoicingMode,
  OrderInvoicePreviewDto,
} from '@core/api/models';
import { injectT, type TranslateFn } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { apiProblem, problemMessage } from '@core/interceptors/error/http-utils';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, FileDownloadHelper, runBusy } from '@core/ui';
import { heldValue, valueOr } from '@core/utils/resource-value';
import { ValidationMessage } from '@shared/forms/validation-message';
import {
  isPartlyClosed,
  isUnresolved,
  mayBeIssued,
  needsNoInvoice,
} from '@shared/invoicing/invoice-labels';
import {
  isLaborShare,
  laborShareBounds,
  ORDER_LABOR_SHARE,
  RETYPE_DEBOUNCE_MS,
} from '@shared/invoicing/labor-share';
import { finalize, lastValueFrom } from 'rxjs';

/** The server's refusal of an order ikas closed in part (`InvoicingErrors.OrderPartlyClosed`). */
const PARTLY_CLOSED = 'Invoicing.Order.PartlyClosed';

/** The workmanship share the owner gives this order's invoice; null leaves it to the tenant's own. */
export interface OrderInvoiceShare {
  laborSharePercent: number | null;
}

/** Everything the order drawer shows and does about the order's invoice from KuyumSmart. */
export interface OrderInvoicing {
  /** Only the owner issues, asks after or retries an invoice; everyone reads it. */
  readonly isOwner: Signal<boolean>;
  /** Our invoice for the order in the tenant's current mode, or null. */
  readonly invoice: Signal<InvoiceStateDto | null>;
  /** The invoice the order would get at the share in the box — figured by the server, not issued. */
  readonly preview: Signal<OrderInvoicePreviewDto | undefined>;
  /**
   * The share the invoice is issued at, seeded with the tenant's own. 0 is a share here — the invoice then has no
   * workmanship line — and above {@link ORDER_LABOR_SHARE}'s most is refused, as the server refuses it.
   */
  readonly shareForm: FieldTree<OrderInvoiceShare>;
  /** The order can be invoiced at the tenant's share, so the box is offered — and stays while a share typed is refused. */
  readonly shareOpen: Signal<boolean>;
  /** The share in the box is 0, and the figures on screen are at it: a plain sale, VAT on all of it, no workmanship line. */
  readonly noLaborLine: Signal<boolean>;
  readonly previewLoading: Signal<boolean>;
  /** Why the order gets no invoice: cancelled, invoiced in ikas, settings unfinished — the server's words. */
  readonly previewRefusal: Signal<string | null>;
  /**
   * The preview refused an order ikas closed in part that has no invoice here yet — its words tell the owner to press
   * "Başka yerde kestim", which the server takes without a row (it records the order as such first).
   */
  readonly canMarkPartlyClosed: Signal<boolean>;
  /**
   * An invoice may still come from here, for the owner: ikas has none, ours is absent, refused or held, and ikas has
   * not closed the order, all or part.
   */
  readonly issuable: Signal<boolean>;
  /** The button may be offered: the owner, an order with no invoice anywhere (or ours refused), a preview in hand. */
  readonly canIssue: Signal<boolean>;
  /** The issue button's words: what it will cut, in the tenant's mode — or that it tries again. */
  readonly issueLabel: Signal<string>;
  readonly refreshing: Signal<boolean>;
  readonly downloading: Signal<boolean>;
  /** The invoice's PDF preview is on its way. */
  readonly previewingFile: Signal<boolean>;
  /** The owner's "Hallettim" is on its way. */
  readonly handlingClosure: Signal<boolean>;
  issue(): void;
  refresh(): Promise<void>;
  download(): Promise<void>;
  /**
   * The PDF the issue would cut, at the share in the box — rendered by PayFlex without issuing it, so no invoice number
   * is taken; the demo draws it watermarked.
   */
  previewFile(): Promise<void>;
  /** The owner invoiced the order elsewhere: off the list of orders left without an invoice. */
  markInvoicedElsewhere(): void;
  /** That mark was a mistake: the order goes back to what it was before it — refused, unissuable or held. */
  undoInvoicedElsewhere(): void;
  /** The owner holds an order left without an invoice: off the list, out of the automatic run, issuable by hand. */
  defer(): void;
  /** The owner has dealt with a cancellation or refund of an invoiced order; the warning goes. */
  handleClosure(): void;
}

/**
 * The issue button's words. It tries again only for an invoice that went wrong — refused, or not invoiceable
 * here; an order held for now, or never tried, is issued as any order is, named for what it will cut.
 */
export function orderIssueLabel(
  status: InvoiceStatus | null | undefined,
  mode: InvoicingMode,
  t: TranslateFn,
): string {
  return isUnresolved(status) ? t('invoicing.retryIssue') : t(`invoicing.issue.action.${mode}`);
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
 * invoice — the toast says it once, and the drawer then shows it with the way to try again. So is a
 * refusal because the tenant's mode moved since the drawer opened: read again, the preview names the new
 * one.</p>
 *
 * @param changed Runs the moment the server answered a command, whatever the answer: the caller tells the lists
 *   read from our records at once, and reads the order again from ikas.
 */
export function injectOrderInvoicing(
  order: Signal<IkasOrderDetailDto | undefined>,
  changed: () => void,
): OrderInvoicing {
  const api = inject(MarketplaceIkasService);
  const confirm = inject(ConfirmDialogHelper);
  const fileDownload = inject(FileDownloadHelper);
  const validation = inject(ValidationMessage);
  const t = injectT();
  const isOwner = inject(SessionStore).isTenantAdmin;

  const invoice = computed(() => order()?.invoice ?? null);

  /**
   * An invoice could still be issued here — ikas has none, and ours is absent, refused or held. Not once ikas is known
   * to have closed the order, all of it or part: the card already says why none comes from here, and a preview asked
   * for anyway would only be refused beneath it, saying it twice.
   */
  const issuable = computed(() => {
    const current = order();
    const ours = invoice();
    return (
      isOwner() &&
      !!current &&
      current.invoices.length === 0 &&
      (!ours || (mayBeIssued(ours.status) && !needsNoInvoice(ours) && !isPartlyClosed(ours)))
    );
  });

  // Suppressed: a refusal is an answer the section shows in place of the figures, not a fault to toast.
  // Asked again whenever the order is read again, not only for another order: after an issue refused
  // because the tenant's mode moved, the confirm has to name the mode as it now is.
  const previewResource = rxResource({
    params: () => {
      const current = order();
      return issuable() && current ? { orderId: current.id, read: current } : undefined;
    },
    stream: ({ params }) =>
      api.previewIkasOrderInvoice(params.orderId, undefined, suppressErrors()),
  });

  /** At the tenant's own share: who it goes to, the mode, and the share the box starts from. */
  const basis = valueOr(previewResource, undefined);
  const canMarkPartlyClosed = computed(
    () => !invoice() && apiProblem(previewResource.error())?.code === PARTLY_CLOSED,
  );

  // ── the share, as the owner types it ──────────────────────────────────────
  // Typed, sent, and figured by the server — the rule that issues it. Nothing is issued until the figures on screen
  // are the ones the box gives. A share the form refuses stays in the box, is said where the figures would be, and is
  // never sent; the box is told no bound, which it would enforce by moving the figure (see `laborShareBounds`).

  const own = computed(() => basis()?.figures.laborSharePercent ?? null);
  // Seeded once per order. The order read again — after PayFlex refused the issue, say — asks for its preview again,
  // and a seed that followed it would put the tenant's share back in the box: "try again" would go at that, not at the
  // share the owner typed.
  const heldBasis = heldValue(previewResource);
  const seed = computed(
    () => ({ orderId: order()?.id, own: heldBasis()?.figures.laborSharePercent ?? null }),
    { equal: (a, b) => a.orderId === b.orderId && a.own === b.own },
  );
  const share = linkedSignal<OrderInvoiceShare>(() => ({ laborSharePercent: seed().own }));
  const shareForm = form(share, (path) =>
    laborShareBounds(path.laborSharePercent, ORDER_LABOR_SHARE),
  );
  const shareRefusal = computed(() => {
    const crossed = shareForm.laborSharePercent().errors().at(0);
    return crossed ? validation.resolve(crossed, t('invoicing.rule.laborShare')) : null;
  });

  const typing = computed(() => share().laborSharePercent);
  const typed = debounced(typing, RETYPE_DEBOUNCE_MS);
  const settled = computed(() => typed.hasValue() && typed.value() === typing());

  /** The share the typing stopped on, where it moved off the tenant's own and is one an invoice can carry. */
  const moved = computed(
    () => {
      const current = order();
      if (!current || !basis() || !typed.hasValue()) return undefined;

      const laborSharePercent = typed.value();
      return laborSharePercent === null ||
        laborSharePercent === own() ||
        !isLaborShare(laborSharePercent, ORDER_LABOR_SHARE)
        ? undefined
        : { orderId: current.id, laborSharePercent };
    },
    {
      equal: (a, b) => a?.orderId === b?.orderId && a?.laborSharePercent === b?.laborSharePercent,
    },
  );

  const retypedResource = rxResource({
    params: () => moved(),
    stream: ({ params: { orderId, laborSharePercent } }) =>
      api.previewIkasOrderInvoice(orderId, { laborSharePercent }, suppressErrors()),
  });

  /** Held through the next one, so the figures stay put while a share just typed is worked out. */
  const retyped = heldValue(retypedResource);
  const preview = computed(() => (moved() ? (retyped() ?? basis()) : basis()));
  const previewLoading = computed(() => previewResource.isLoading() || retypedResource.isLoading());

  /** Why the order gets no invoice; else the bound the share typed crossed; else why none at that share. */
  const previewRefusal = computed(() => {
    if (previewResource.error()) {
      return problemMessage(previewResource.error(), t('invoicing.previewFailed'));
    }
    const refused = shareRefusal();
    if (refused) return refused;

    const error = moved() ? retypedResource.error() : undefined;
    return error ? problemMessage(error, t('invoicing.previewFailed')) : null;
  });

  const refreshing = signal(false);
  const downloading = signal(false);
  const previewingFile = signal(false);
  const handlingClosure = signal(false);

  // The mode the button names before the preview is in: the demo's, the one a tenant starts in.
  const buttonMode = computed(() => preview()?.mode ?? 'Simulation');
  const shareOpen = computed(() => issuable() && previewResource.hasValue());

  return {
    isOwner,
    invoice,
    preview,
    shareForm,
    shareOpen,
    // The server's answer, not the box's: an order it figures as a plain sale has no workmanship line.
    noLaborLine: computed(
      () => settled() && !previewLoading() && preview()?.figures.scheme === 'Standard',
    ),
    previewLoading,
    previewRefusal,
    canMarkPartlyClosed,
    issuable,
    canIssue: computed(() => shareOpen() && settled() && !previewLoading() && !previewRefusal()),
    issueLabel: computed(() => orderIssueLabel(invoice()?.status, buttonMode(), t)),
    refreshing: refreshing.asReadonly(),
    downloading: downloading.asReadonly(),
    previewingFile: previewingFile.asReadonly(),
    handlingClosure: handlingClosure.asReadonly(),

    issue(): void {
      const current = order();
      const mode = preview()?.mode;
      if (!current || !mode) return;

      // The mode the confirm names travels with the request: moved meanwhile — another tab, another admin — the
      // server refuses rather than cut a real invoice the owner was told was a demo. So does the share on screen;
      // an empty box leaves it to the tenant's own.
      const { laborSharePercent } = share();
      confirm.confirmAction(
        () =>
          api
            .issueIkasOrderInvoice(current.id, { orderId: current.id, mode, laborSharePercent })
            .pipe(finalize(changed)),
        {
          header: t('invoicing.issue.title', { number: current.orderNumber }),
          message: t(`invoicing.issue.message.${mode}`),
          successMessage: t(`invoicing.issue.success.${mode}`),
          severity: mode === 'PayFlexLive' ? 'warn' : 'info',
          acceptLabel: t('invoicing.issue.button'),
          acceptIcon: 'pi pi-file-plus',
        },
      );
    },

    async refresh(): Promise<void> {
      const current = order();
      if (!current || refreshing()) return;

      // PayFlex not answering is the global interceptor's toast, not ours.
      await runBusy(
        refreshing,
        () => lastValueFrom(api.refreshIkasOrderInvoice(current.id)),
        changed,
      );
    },

    markInvoicedElsewhere(): void {
      const current = order();
      if (!current || !(mayBeIssued(invoice()?.status) || canMarkPartlyClosed())) return;

      confirm.confirmAction(
        () => api.markIkasOrderInvoicedElsewhere(current.id).pipe(finalize(changed)),
        {
          header: t('invoicing.elsewhere.title', { number: current.orderNumber }),
          message: t('invoicing.elsewhere.message'),
          successMessage: t('invoicing.elsewhere.done'),
          severity: 'info',
          acceptLabel: t('invoicing.elsewhere.button'),
          acceptIcon: 'pi pi-check-square',
        },
      );
    },

    // Asked first, though the issue button takes it back: the order leaves the list and the automatic run, and the
    // owner should know both before the row says "Şimdilik kesme". Read again whatever the answer, like the mark: a
    // 409 (it was issued or marked from another tab) leaves a drawer that no longer says what is.
    defer(): void {
      const current = order();
      if (!current || !isUnresolved(invoice()?.status)) return;

      confirm.confirmAction(() => api.deferIkasOrderInvoice(current.id).pipe(finalize(changed)), {
        header: t('invoicing.defer.title', { number: current.orderNumber }),
        // Named as the button will read once the order is held — not the "try again" it reads now.
        message: t('invoicing.defer.message', {
          button: orderIssueLabel('Deferred', buttonMode(), t),
        }),
        successMessage: t('invoicing.defer.done'),
        severity: 'info',
        acceptLabel: t('invoicing.defer.button'),
        acceptIcon: 'pi pi-pause',
      });
    },

    // Not asked: it hides a warning and nothing else, and the owner pressed it to be rid of it. Read again whatever
    // the answer — a 409 means it was handled from another tab, which the drawer should then say.
    handleClosure(): void {
      const current = order();
      if (!current || handlingClosure() || !invoice()?.closureOpen) return;

      void runBusy(handlingClosure, () =>
        lastValueFrom(api.handleIkasOrderClosure(current.id)).finally(changed),
      );
    },

    // Asked first, though marking again takes it back: an order put back as it was can be invoiced from here — and
    // one refused for the account's fault is retried by the automatic run, which would cut a second invoice for an
    // order that was invoiced elsewhere. Read again whatever the answer, like the mark: a refusal (taken back from
    // another tab, recorded in ikas since) leaves a drawer that no longer says what is.
    undoInvoicedElsewhere(): void {
      const current = order();
      if (!current || invoice()?.status !== 'InvoicedElsewhere') return;

      confirm.confirmAction(
        () => api.undoIkasOrderInvoicedElsewhere(current.id).pipe(finalize(changed)),
        {
          header: t('invoicing.elsewhere.undoTitle', { number: current.orderNumber }),
          message: t('invoicing.elsewhere.undoMessage'),
          successMessage: t('invoicing.elsewhere.undone'),
          severity: 'warn',
          acceptLabel: t('invoicing.elsewhere.undo'),
          acceptIcon: 'pi pi-undo',
        },
      );
    },

    async download(): Promise<void> {
      const current = order();
      const ours = invoice();
      if (!current || !ours || downloading()) return;

      await runBusy(downloading, async () => {
        const blob = await lastValueFrom(api.downloadIkasOrderInvoice(current.id));
        fileDownload.saveAs(blob, `fatura-${ours.invoiceNumber ?? current.orderNumber}.pdf`);
      });
    },

    // At the share on screen, as the issue would cut it; an empty box leaves it to the tenant's own. A refusal — the
    // order's, or the one PayFlex would refuse the send for — is the global interceptor's toast, in the server's words.
    async previewFile(): Promise<void> {
      const current = order();
      if (!current || previewingFile()) return;

      const { laborSharePercent } = share();
      await runBusy(previewingFile, async () => {
        const blob = await lastValueFrom(
          api.previewIkasOrderInvoiceFile(
            current.id,
            laborSharePercent === null ? undefined : { laborSharePercent },
          ),
        );
        fileDownload.saveAs(blob, `onizleme-${current.orderNumber}.pdf`);
      });
    },
  };
}
