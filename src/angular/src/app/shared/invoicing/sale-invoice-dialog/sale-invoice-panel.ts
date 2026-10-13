import { HttpErrorResponse } from '@angular/common/http';
import {
  Component,
  computed,
  debounced,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import type {
  PreviewSaleInvoiceParams,
  SaleInvoiceBadgeDto,
  SaleInvoiceDto,
} from '@core/api/models';
import { SalesService } from '@core/api/sales/sales.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { apiProblem, problemMessage } from '@core/interceptors/error/http-utils';
import { FileDownloadHelper, runBusy, ToastHelper } from '@core/ui';
import { heldValue, valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { ValidationMessage } from '@shared/forms/validation-message';
import { LoadError } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { catchError, lastValueFrom, map, of, tap, throwError } from 'rxjs';
import { InvoiceFigures } from '../invoice-figures/invoice-figures';
import { isUnresolved } from '../invoice-labels';
import { InvoiceState } from '../invoice-state/invoice-state';
import { isLaborShare, laborShareBounds } from '../labor-share';
import { LaborShareWarning } from '../labor-share-warning/labor-share-warning';
import type { SaleInvoiceChange, SaleInvoiceTarget } from './sale-invoice-target';

/** A fiş is invoiced in lira and in nothing else — the server refuses any other. */
const INVOICE_CURRENCY = 'TRY';

/** The server's answer to "the fiş's invoice" where it has none in the shop's mode. */
const NOT_INVOICED = 'Invoicing.Invoice.NotFound';

/** Its refusal to figure or issue an invoice for a fiş that has one — issued, or on its way. */
const HAS_ITS_INVOICE: ReadonlySet<string | null | undefined> = new Set([
  'Invoicing.Invoice.AlreadyIssued',
  'Invoicing.Invoice.InProgress',
]);

/** How long the figures wait for the typing to stop before the server is asked again. */
const RETYPE_DEBOUNCE_MS = 400;

/**
 * Whether a failed preview is a refusal the server explained — a domain error with its code, or a field
 * it refused — rather than no answer at all: a dropped connection, a timeout, its own fault. A refusal
 * (no customer, an exchange) has nothing to retry; no answer is nearly always transient, and one tap
 * away from figures.
 */
function isRefusal(error: unknown): boolean {
  if (!(error instanceof HttpErrorResponse) || error.status < 400 || error.status >= 500) {
    return false;
  }

  const problem = apiProblem(error);
  return !!problem?.code || Object.keys(problem?.errors ?? {}).length > 0;
}

/** The share and the rate the invoice is issued at, as the two boxes hold them. */
interface Terms {
  laborSharePercent: number | null;
  vatPercent: number | null;
}

const sameTerms = (a: Terms | undefined, b: Terms | undefined): boolean =>
  a?.laborSharePercent === b?.laborSharePercent && a?.vatPercent === b?.vatPercent;

/** The typed value where it differs from the shop's own; nothing where it does not, or the box is empty. */
const movedOff = (typed: number | null, own: number | null): number | undefined =>
  typed === null || typed === own ? undefined : typed;

/**
 * Whether two badges say the same of a fiş's invoice: where it stands, in which mode, under which number,
 * and whether it may still be issued.
 *
 * <p><b>`refusal` is left out.</b> Only the fiş's own screen is told why a sale gets no invoice, and the
 * invoice endpoints never are — so held against a badge of theirs, a fiş opened from that screen would read
 * as moved every time it was opened.</p>
 */
const sameBadge = (a: SaleInvoiceBadgeDto, b: SaleInvoiceBadgeDto): boolean =>
  a.status === b.status &&
  a.mode === b.mode &&
  a.invoiceNumber === b.invoiceNumber &&
  a.canIssue === b.canIssue;

/**
 * One opening of the fiş's invoice dialog: the invoice the fiş has — its state, its PDF — or, while it has
 * none, the one it would get and the button's worth of issuing it.
 *
 * <p><b>A new one per opening</b> ({@link SaleInvoiceDialog} keys it so): what is typed, what was previewed
 * and what was issued here belong to this opening alone, and none of it has to be reset for the next.</p>
 *
 * <p><b>The figures are the server's.</b> The share and the rate are the only things typed; every change
 * of either is sent back and the invoice figured again there — the same rule that issues it. Nothing is
 * issued until the figures on screen are the ones those two boxes give.</p>
 *
 * <p><b>A share no invoice can carry is refused here, as typed.</b> It stays in the box, the bound it
 * crossed is said where the figures would be, the server is not asked and the button has nothing to
 * issue. The box itself is told no bound: it would move the figure to the bound, and the invoice would
 * go out at a share nobody typed.</p>
 *
 * <p><b>The dialog is the confirmation.</b> It names the buyer, shows the invoice to the kuruş and says
 * which mode it goes out in; a second "are you sure" over that would only be tapped through.</p>
 *
 * <p><b>The badge it is opened with is a hint, the server's answer the fact.</b> The screen behind drew its
 * chip a while ago: the fiş may have been invoiced since from another tab, its invoice may have settled, or
 * the shop may have changed mode and the invoice named be another mode's. Whichever the server says, the
 * panel follows — and tells the screen behind what it learned, in the server's own words: every answer
 * about a fiş's invoice comes with the fiş's badge, and that badge is what is handed on.</p>
 */
@Component({
  selector: 'app-sale-invoice-panel',
  imports: [
    FloatLabel,
    InputNumber,
    InvoiceFigures,
    InvoiceState,
    LaborShareWarning,
    LoadError,
    Message,
    SelectButton,
    SIGNAL_FORM,
  ],
  templateUrl: './sale-invoice-panel.html',
})
export class SaleInvoicePanel {
  private readonly api = inject(SalesService);
  private readonly toast = inject(ToastHelper);
  private readonly fileDownload = inject(FileDownloadHelper);
  private readonly validation = inject(ValidationMessage);
  protected readonly t = injectT();
  protected readonly locale = inject(LOCALE_ID);
  protected readonly currency = INVOICE_CURRENCY;

  readonly fis = input.required<SaleInvoiceTarget>();

  /** The invoice moved under this opening; the screen behind the dialog redraws its chip from it. */
  readonly changed = output<SaleInvoiceChange>();

  // ── the invoice the fiş has ──────────────────────────────────────────────

  /** The fiş has an invoice, as far as this opening knows: its badge's word, until the server's corrects it. */
  private readonly invoiced = linkedSignal(() => this.fis().badge.status !== null);

  /**
   * Asked only where the fiş is known to have one: a fiş with none has nothing to read, and asking would be
   * answered with a refusal. Suppressed: the panel draws its own failure, with its retry.
   */
  private readonly invoiceResource = rxResource({
    params: () => (this.invoiced() ? { id: this.fis().id } : undefined),
    stream: ({ params }) =>
      this.api.getSaleInvoice(params.id, suppressErrors()).pipe(
        // The answer is two things: the invoice, which the panel keeps, and the fiş's badge as the
        // server now gives it, which is the screen behind's.
        tap(({ badge }) => this.tellIfMoved(badge)),
        map(({ invoice }) => invoice),
        catchError((error: unknown) => {
          if (apiProblem(error)?.code !== NOT_INVOICED) return throwError(() => error);

          // The invoice the badge named is not the fiş's in the mode the shop is in now. "None" is an
          // answer, not a fault: the fiş is offered the invoice it would get.
          this.invoiced.set(false);
          return of(null);
        }),
      ),
  });

  protected readonly invoice = valueOr(this.invoiceResource, null);
  protected readonly invoiceLoading = this.invoiceResource.isLoading;
  protected readonly invoiceFailed = computed(() => !!this.invoiceResource.error());

  protected reloadInvoice(): void {
    this.invoiceResource.reload();
  }

  /** An invoice may still come from here: the fiş has none, or the one it has was refused. */
  readonly issuable = computed(() => {
    const invoice = this.invoice();
    return invoice ? isUnresolved(invoice.status) : !this.invoiced();
  });

  /**
   * What every command here answers with: the invoice as it now is, which is shown — and the fiş's badge as
   * the server now gives it, which is told to the screen behind.
   *
   * <p><b>The server's badge, never one worked out here.</b> It is built by the code the fiş lists are drawn
   * from, so whether the invoice may still be issued is the server's answer. It used to be worked out here
   * from the invoice's status — "refused, so it can be tried again" — a second statement of a rule the
   * server already answers, and one that could not know what the server knows of the fiş.</p>
   */
  private keep({ invoice, badge }: SaleInvoiceDto): void {
    this.invoiceResource.set(invoice);
    this.changed.emit({ saleId: this.fis().id, badge });
  }

  /**
   * The badge just read is told to the screen behind only where it is news to it — settled since its chip
   * was drawn, one the chip had not heard of, or one that may no longer be issued. The same again would only
   * make that screen redraw.
   */
  private tellIfMoved(read: SaleInvoiceBadgeDto): void {
    if (sameBadge(read, this.fis().badge)) return;

    this.changed.emit({ saleId: this.fis().id, badge: read });
  }

  /**
   * The server says the fiş has its invoice where this opening thought it had none, or only a refused
   * one — issued since, from another tab or by another hand. It is read, and shown in place of the offer.
   */
  private readItsInvoice(): void {
    if (this.invoiced()) this.invoiceResource.reload();
    else this.invoiced.set(true);
  }

  // ── the invoice it would get ─────────────────────────────────────────────

  private preview$(id: number, moved?: PreviewSaleInvoiceParams) {
    // Suppressed: a refusal is an answer shown in place of the figures, not a fault to toast.
    return this.api.previewSaleInvoice(id, moved, suppressErrors()).pipe(
      tap({
        error: (error: unknown) => {
          if (HAS_ITS_INVOICE.has(apiProblem(error)?.code)) this.readItsInvoice();
        },
      }),
    );
  }

  /**
   * The invoice at the shop's own share and rate — and with it who the buyer is, how the fiş is taxed and
   * which rates it may take. Asked once per opening; what is typed afterwards is {@link retypedResource}'s.
   */
  private readonly basisResource = rxResource({
    params: () => (this.issuable() ? { id: this.fis().id } : undefined),
    stream: ({ params }) => this.preview$(params.id),
  });

  protected readonly basis = valueOr(this.basisResource, undefined);

  /** The shop's own share and rate for this fiş, once the first preview has brought them. */
  private readonly own = computed<Terms | undefined>(
    () => {
      const basis = this.basis();
      return (
        basis && {
          laborSharePercent: basis.defaultLaborSharePercent,
          vatPercent: basis.defaultVatPercent,
        }
      );
    },
    { equal: sameTerms },
  );

  /** Seeded with the shop's own share and rate when they arrive; the issuer's from there on. */
  private readonly terms = linkedSignal<Terms>(() => ({
    laborSharePercent: this.own()?.laborSharePercent ?? null,
    vatPercent: this.own()?.vatPercent ?? null,
  }));

  /**
   * The share's bounds and nothing else: the rate is one of the server's own, tapped and never typed.
   * The bounds are the form's and not the box's — see {@link laborShareBounds}.
   */
  protected readonly termsForm = form(this.terms, (path) =>
    laborShareBounds(path.laborSharePercent),
  );

  /**
   * Why the share in the box cannot be an invoice's — the bound it crossed, in the sentence every form
   * says it in — or null. Read from the box as it is typed in, not once the typing has stopped: the
   * figures under it are another share's from the first key on.
   */
  private readonly shareRefusal = computed(() => {
    const crossed = this.termsForm.laborSharePercent().errors().at(0);
    return crossed ? this.validation.resolve(crossed, this.t('invoicing.rule.laborShare')) : null;
  });

  /** The two boxes once the typing has stopped. */
  private readonly typed = debounced(this.terms, RETYPE_DEBOUNCE_MS, { equal: sameTerms });

  /** The figures on screen are those the two boxes give: nothing typed is still waiting to be figured. */
  private readonly settled = computed(
    () => this.typed.hasValue() && sameTerms(this.typed.value(), this.terms()),
  );

  /**
   * What was moved off the shop's own share and rate — nothing while both boxes still hold them, or are
   * empty. By value, so typing a figure and typing it back asks nothing twice.
   *
   * <p>Nothing, too, for a share the form refuses: there is no invoice at it to figure. Asked of the
   * figure the typing stopped on, which is the one that would travel — the form has by then moved on to
   * whatever is being typed over it.</p>
   */
  private readonly moved = computed<(PreviewSaleInvoiceParams & { id: number }) | undefined>(
    () => {
      const own = this.own();
      if (!own || !this.issuable() || !this.typed.hasValue()) return undefined;

      const typed = this.typed.value();
      if (!isLaborShare(typed.laborSharePercent)) return undefined;

      const laborSharePercent = movedOff(typed.laborSharePercent, own.laborSharePercent);
      const vatPercent = movedOff(typed.vatPercent, own.vatPercent);
      return laborSharePercent === undefined && vatPercent === undefined
        ? undefined
        : { id: this.fis().id, laborSharePercent, vatPercent };
    },
    {
      equal: (a, b) =>
        a?.id === b?.id &&
        a?.laborSharePercent === b?.laborSharePercent &&
        a?.vatPercent === b?.vatPercent,
    },
  );

  /** The invoice at the share and the rate typed — asked only while they differ from the shop's own. */
  private readonly retypedResource = rxResource({
    params: () => this.moved(),
    stream: ({ params: { id, ...moved } }) => this.preview$(id, moved),
  });

  /** Held through the next one, so the figures stay put while a figure just typed is worked out. */
  private readonly retyped = heldValue(this.retypedResource);

  /** The figures the two boxes give: the retyped ones while anything is moved, the shop's own otherwise. */
  protected readonly figures = computed(
    () => (this.moved() ? (this.retyped() ?? this.basis()) : this.basis())?.figures ?? null,
  );

  protected readonly previewLoading = computed(
    () => this.basisResource.isLoading() || this.retypedResource.isLoading(),
  );

  /** The preview the figures hang on failed: the shop's own first, else the one at the share typed. */
  private readonly previewError = computed(
    () => this.basisResource.error() ?? (this.moved() ? this.retypedResource.error() : undefined),
  );

  /**
   * The preview got no answer — see {@link isRefusal} — and is drawn as a load error with its retry, not
   * as a refusal: a warning with no way back left the button off until the dialog was opened again.
   */
  protected readonly previewUnanswered = computed(() => {
    const error = this.previewError();
    return !!error && !isRefusal(error);
  });

  /** Asks the failed preview again — the one the figures were waiting on. */
  protected retryPreview(): void {
    if (this.basisResource.error()) this.basisResource.reload();
    else this.retypedResource.reload();
  }

  /**
   * Why the fiş gets no invoice — no customer, an exchange, settings unfinished — in the server's words;
   * or, where the server has nothing against the fiş, why it gets none at the share typed. A preview
   * that got no answer is not a refusal and is not said here ({@link previewUnanswered}).
   */
  protected readonly previewRefusal = computed(() => {
    const unfigurable = this.basisResource.error();
    if (unfigurable) {
      return isRefusal(unfigurable)
        ? problemMessage(unfigurable, this.t('invoicing.previewFailed'))
        : null;
    }

    const shareRefusal = this.shareRefusal();
    if (shareRefusal) return shareRefusal;

    const error = this.moved() ? this.retypedResource.error() : undefined;
    return error && isRefusal(error)
      ? problemMessage(error, this.t('invoicing.previewFailed'))
      : null;
  });

  /** A gold or a silver fiş is split by a share; a fixed-price one is taxed whole and has none to type. */
  protected readonly splitByShare = computed(() => this.basis()?.scheme !== 'Standard');

  /** The rates the law allows, each written the way the reader's language writes a percentage. */
  protected readonly vatOptions = computed(() =>
    (this.basis()?.allowedVatPercents ?? []).map((rate) => ({
      value: rate,
      label: this.t('invoicing.sale.vatOption', { rate }),
    })),
  );

  // ── issuing it ───────────────────────────────────────────────────────────

  readonly issuing = signal(false);
  protected readonly refreshing = signal(false);
  protected readonly downloading = signal(false);

  /** The mode the invoice would go out in — the button is named and coloured by it. */
  readonly mode = computed(() => this.basis()?.mode ?? this.fis().badge.mode);

  /** What the button says: what it will cut, in the shop's mode — or that it tries a refused one again. */
  readonly issueLabel = computed(() => {
    if (!this.issuable()) return null;
    return isUnresolved(this.invoice()?.status)
      ? this.t('invoicing.retryIssue')
      : this.t(`invoicing.issue.action.${this.mode()}`);
  });

  /** There are figures, they are the ones the boxes give, and nothing is in flight. */
  readonly canIssue = computed(
    () =>
      this.issuable() &&
      !!this.figures() &&
      !this.previewRefusal() &&
      !this.previewUnanswered() &&
      !this.previewLoading() &&
      this.settled(),
  );

  /**
   * Issues the invoice at the share and the rate on screen, in the mode the dialog named.
   *
   * <p>The mode travels with the request: moved meanwhile — another tab, another admin — the server refuses
   * rather than cut a real invoice the issuer was told was a demo.</p>
   *
   * <p><b>Whatever the outcome, what the fiş now has is read.</b> A refusal from PayFlex is kept on the
   * invoice: the toast says it once, and the panel then shows it with the way to try again.</p>
   */
  async issue(): Promise<void> {
    const basis = this.basis();
    if (!basis || !this.canIssue() || this.issuing()) return;

    const { id } = this.fis();
    const { laborSharePercent, vatPercent } = this.terms();
    const mode = basis.mode;

    await runBusy(this.issuing, async () => {
      try {
        const issued = await lastValueFrom(
          this.api.issueSaleInvoice(id, { id, mode, laborSharePercent, vatPercent }),
        );
        this.keep(issued);
        this.toast.success(this.t(`invoicing.issue.success.${mode}`));
      } catch {
        // Reported by the global interceptor. Held busy while what it left behind is read.
        await this.readAfterRefusal(id);
      }
    });
  }

  /**
   * After a refused issue: the invoice PayFlex refused, if the attempt got that far — or, where nothing
   * was claimed (the mode moved, the card changed), the preview again, which now says so.
   */
  private async readAfterRefusal(id: number): Promise<void> {
    try {
      // Suppressed: "no invoice" is the ordinary answer here, not a fault.
      this.keep(await lastValueFrom(this.api.getSaleInvoice(id, suppressErrors())));
    } catch {
      this.basisResource.reload();
    }
  }

  /** Asks PayFlex what became of an invoice it has not settled yet. Its not answering is the interceptor's toast. */
  protected async refresh(): Promise<void> {
    if (this.refreshing()) return;

    const { id } = this.fis();
    await runBusy(this.refreshing, async () =>
      this.keep(await lastValueFrom(this.api.refreshSaleInvoice(id))),
    );
  }

  protected async download(): Promise<void> {
    const invoice = this.invoice();
    if (!invoice || this.downloading()) return;

    const { id, documentNo } = this.fis();
    await runBusy(this.downloading, async () => {
      const blob = await lastValueFrom(this.api.downloadSaleInvoice(id));
      this.fileDownload.saveAs(blob, `fatura-${invoice.invoiceNumber ?? documentNo ?? id}.pdf`);
    });
  }
}
