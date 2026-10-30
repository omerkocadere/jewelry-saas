import { DatePipe, DOCUMENT } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  LOCALE_ID,
  numberAttribute,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import type { SaleInvoiceBadgeDto } from '@core/api/models';
import { SalesService } from '@core/api/sales/sales.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { isUnresolved, saleRefusalReason } from '@shared/invoicing/invoice-labels';
import {
  SaleInvoiceChip,
  showsSaleInvoice,
} from '@shared/invoicing/sale-invoice-chip/sale-invoice-chip';
import { SaleInvoiceDialog } from '@shared/invoicing/sale-invoice-dialog/sale-invoice-dialog';
import type { SaleInvoiceTarget } from '@shared/invoicing/sale-invoice-dialog/sale-invoice-target';
import { fineUnitOf, toLegRows } from '@shared/legs/leg-rows';
import { balanceToneClass, formatFine, formatMoney, SettlementPipe } from '@shared/money';
import { GuideDrawer, LoadError, PageHeader, readDocumentEarning, whatsappUrl } from '@shared/ui';
import { ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { identificationNotes } from './identification-notes';
import { SaleEarnings } from './sale-earnings/sale-earnings';
import { SaleLegs } from './sale-legs/sale-legs';

/**
 * One fiş, its legs, what it earned, and the two things that may still happen to it.
 *
 * <p>The legs sit on two cards, Çıkan and Giren, each row carrying a two-letter code (AS is a sale,
 * NG and HG are receipts, CA and CB what was left on the account). What the fiş earned is a figure of
 * the whole document — the has that came in less the has that went out — so it is written out once,
 * under both, for a reader the server let see it. See {@link SaleLegs} and {@link SaleEarnings}.</p>
 *
 * <p><b>This screen is also the printed fiş.</b> There is no server-rendered PDF: the labels here
 * come from {@link ValuableNamer}, the i18n catalog and the locale's own number formatting, and a
 * second renderer on the server would have to reproduce all three and would drift from this one the
 * first time a coin was renamed. `styles/print.css` drops the shell and forces black on white; what
 * the customer gets on paper is what the jeweler is looking at, less the tenant's own reasoning.</p>
 */
@Component({
  selector: 'app-sale-detail',
  imports: [
    ButtonDirective,
    Card,
    DatePipe,
    GuideDrawer,
    LoadError,
    Message,
    PageHeader,
    RouterLink,
    SaleEarnings,
    SaleInvoiceChip,
    SaleInvoiceDialog,
    SaleLegs,
    SettlementPipe,
    Skeleton,
    Tag,
  ],
  templateUrl: './sale-detail.html',
})
export class SaleDetail {
  private readonly api = inject(SalesService);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly document = inject(DOCUMENT);
  private readonly locale = inject(LOCALE_ID);
  private readonly namer = inject(ValuableNamer);
  private readonly session = inject(SessionStore);
  protected readonly t = injectT();

  /** From the route. `numberAttribute` because a route param arrives as a string. */
  readonly id = input.required({ transform: numberAttribute });

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice.
  private readonly resource = rxResource({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => this.api.getSaleById(params.id, suppressErrors()),
  });

  protected readonly sale = valueOr(this.resource, null);
  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected reload(): void {
    this.resource.reload();
  }

  /** The tenant's own name, off the session profile — the heading on the page the customer keeps. */
  protected readonly tenantName = computed(() => this.session.user()?.tenantName ?? '');

  /** Undefined until the fiş lands, so the header does not print a lone separator while loading. */
  protected readonly headerSubtitle = computed(() => {
    const s = this.sale();

    return s ? `${s.vaultName} · ${s.sellerFullName}` : undefined;
  });

  /**
   * Every leg of the fiş, drawn once — read whole by the earnings beside it, and side by side by
   * the legs under it.
   *
   * <p>Measured against the fiş's own drawer: a piece off the shelf, a card that landed at a bank and
   * a debt left on the account each carry the place they are in instead.</p>
   */
  protected readonly legs = computed(() => {
    const s = this.sale();
    if (!s) return [];

    return toLegRows(s.legs, {
      vaultId: s.vaultId,
      metal: fineUnitOf(s.kind),
      locale: this.locale,
      namer: this.namer,
      t: this.t,
    });
  });

  /**
   * Whether the server let this reader see the fiş's earnings figures at all — the profit and every
   * leg's has value.
   *
   * <p><b>Read off the payload, not the role.</b> `EarningsConfidentiality` withholds the profit, the
   * uncomputed flag and every leg's has value together, and a withheld flag is `null` — its own value,
   * never `false`. So this cannot disagree with what actually arrived: a seller's payload carries no
   * has line under any leg, because there is nothing there to draw. Hiding it is an honest UI; the
   * endpoint is the boundary.</p>
   */
  private readonly showsEarnings = computed(() => {
    const s = this.sale();

    return s !== null && s.isProfitUncomputed !== null;
  });

  /**
   * The İşlem kârı block, or null when the fiş prints none — see `readDocumentEarning`.
   *
   * <p><b>A cancelled fiş draws no block, Çıkan and Giren included.</b> It earned nothing: the reports
   * count completed fişler only, and the "İptal" message above says why. The block exists to write
   * the subtraction out, and its two sides without the result would only hand the reader the result
   * to work out. What moved is still true, so the legs above keep their has values.</p>
   */
  protected readonly profit = computed(() => {
    const s = this.sale();

    return s === null ? null : readDocumentEarning(s);
  });

  /**
   * The guide's topics, in reading order.
   *
   * <p>The earnings section explains figures a seller's payload does not carry — see
   * `EarningsConfidentiality` — so it is left out rather than describing figures that are not there.
   * A cancelled fiş keeps it: its legs still carry their has values, and the section says why its
   * profit is not printed.</p>
   */
  protected readonly guideSections = computed(() =>
    this.showsEarnings() ? ['twoSides', 'earnings'] : ['twoSides'],
  );

  /**
   * The rate the fiş's money was valued at, in the fiş's own metal — or null where there is none.
   *
   * <p>A silver fiş converts its lira at the has gümüş rate, so that is the rate that dates it; the
   * gold rate a silver fiş also carries valued nothing on it. A watch is valued at no metal rate at
   * all. Only a gold rate can have been typed at the counter, so only it can be marked so.</p>
   */
  protected readonly sealedRate = computed(() => {
    const s = this.sale();
    if (!s) return null;

    switch (s.kind) {
      case 'Gold':
        return s.pureGoldRate === null
          ? null
          : {
              labelKey: 'sale.sealedRate',
              rate: s.pureGoldRate,
              entered: s.pureGoldRateSource === 'Entered',
            };
      case 'Silver':
        return s.pureSilverRate === null
          ? null
          : { labelKey: 'sale.sealedSilverRate', rate: s.pureSilverRate, entered: false };
      case 'FixedCost':
        return null;
    }
  });

  /**
   * Cancelling reverses drawer movements and a customer's debt, so it is a supervisor's call — the
   * same line the endpoint's policy draws. Hiding the button is an honest UI, never the boundary.
   */
  protected readonly canCancel = computed(
    () => this.session.canManageStore() && this.sale()?.status === 'Completed',
  );

  // ── the fiş's invoice ────────────────────────────────────────────────────

  /**
   * The fiş as the dialog is open for it — named at the tap, the dialog's own from there, and null
   * while the dialog is shut.
   */
  protected readonly invoiceFis = signal<SaleInvoiceTarget | null>(null);

  /** Why this sale gets no invoice from here — the words that stand where the button would. */
  protected readonly invoiceRefusal = computed(() =>
    saleRefusalReason(this.sale()?.invoice?.refusal),
  );

  /**
   * Whether the chip draws anything for this reader. Asked before it is placed: an empty chip still
   * takes the row's gap, and the line under it then starts a step to the right of the lines above.
   */
  protected readonly invoiceChipShown = computed(() =>
    showsSaleInvoice(this.sale()?.invoice ?? null, this.session.canManageStore()),
  );

  /** The owner's line about the customer's identification — see {@link identificationNotes}. */
  protected readonly identificationNotes = computed(() =>
    identificationNotes(this.sale(), this.session.isTenantAdmin()),
  );

  /** Whether the invoice line has anything to say to this reader — a glyph with nothing beside it is noise. */
  protected readonly invoiceLineShown = computed(
    () => this.invoiceChipShown() || this.invoiceRefusal() !== null,
  );

  /**
   * Opens the fiş's invoice: to read it where there is one, to issue it where there is none. The chip
   * that calls this is a button only for whoever issues — the line the endpoints draw.
   */
  protected openInvoice(): void {
    const sale = this.sale();
    if (!sale?.invoice) return;

    this.invoiceFis.set({ id: sale.id, documentNo: sale.documentNo, badge: sale.invoice });
  }

  /**
   * Who owes whom, in words.
   *
   * <p>The figure carries its own sign and the screen colours it, but colour is the one thing a
   * printed page loses — and this is the number the customer came for. Null when the fiş settled:
   * "nothing outstanding" is better said by the row not being there.</p>
   */
  /** The colour "Kalan" is drawn in — the cari screens' own rule: positive, the customer owes. */
  protected readonly balanceTone = balanceToneClass;

  protected readonly residualDirection = computed(() => {
    const amount = this.sale()?.currentAccountAmount ?? 0;
    if (amount > 0) return this.t('sale.customerOwes');
    if (amount < 0) return this.t('sale.tenantOwes');

    return null;
  });

  /**
   * The residual as it was actually written to the ledger, when that was not the document's money.
   *
   * <p>A fiş whose debt was agreed in grams says so here — the lira figure above it is what the
   * goods came to, not what the customer owes. Without this line the two are indistinguishable on
   * the page, and the customer settles the wrong one.</p>
   *
   * <p>In has, to the milligram the ledger holds, and named by its metal: a has gümüş debt printed as
   * bare grams reads as gold to anyone who did not open the fiş. Unsigned — the direction is said in
   * words above it.</p>
   */
  protected readonly metalResidual = computed(() => {
    const s = this.sale();
    if (!s || s.currentAccountAmount === 0) return null;

    const unit = s.currentAccountUnit;
    if (unit !== 'PureGoldGram' && unit !== 'PureSilverGram') return null;

    return {
      amount: formatFine(Math.abs(s.currentAccountUnitAmount), unit, this.locale, this.t),
      rate: s.currentAccountRate,
    };
  });

  /**
   * WhatsApp with the fiş already typed out.
   *
   * <p>The realistic hand-off in this trade, and the reason it beats attaching a file: the jeweler
   * is on a phone with the customer in front of them, and a message that states the document number
   * and what is left outstanding is what actually gets read. The paper copy is one tap away too —
   * printing this page yields it.</p>
   */
  protected readonly whatsappHref = computed(() => {
    const s = this.sale();
    if (!s?.counterpartyPhoneNumber) return null;

    const lines = [
      `${this.tenantName()} — ${this.t('sale.documentNo')}: ${s.documentNo}`,
      `${this.t('sale.itemsTotal')}: ${formatMoney(s.itemsTotal, this.locale, s.currency)}`,
      `${this.t('sale.tendersTotal')}: ${formatMoney(s.tendersTotal, this.locale, s.currency)}`,
    ];

    const direction = this.residualDirection();
    if (direction) {
      const residual =
        this.metalResidual()?.amount ??
        formatMoney(s.currentAccountAmount, this.locale, s.currency);

      lines.push(`${this.t('sale.remaining')}: ${residual} (${direction})`);
    }

    return whatsappUrl(s.counterpartyPhoneNumber, lines.join('\n'));
  });

  /**
   * Prints the page. `print.css` decides what lands on the paper.
   *
   * Through the DOCUMENT token rather than the global `window` — the same reason
   * `FileDownloadHelper` does, and the only way this stays safe to render server-side.
   */
  protected print(): void {
    this.document.defaultView?.print();
  }

  /**
   * Reverses the fiş, behind a confirmation.
   *
   * Through `ConfirmDialogHelper`, which owns the dialog, the in-flight lock and the success toast —
   * so a refusal (a drawer that has already spent what the fiş put into it) surfaces through the
   * interceptor exactly as everywhere else, and this method holds no state of its own.
   *
   * <p><b>An invoiced fiş is still cancelled — and its invoice is not.</b> Cancelling takes back the
   * drawer and the debt; an invoice that went out is taken back where it was issued, by hand. So the
   * confirm names the invoice and says so, rather than leave the tenant believing both are undone.</p>
   */
  protected cancel(): void {
    const sale = this.sale();
    if (!sale) return;

    const confirmation = this.t('sale.cancelConfirm', { documentNo: sale.documentNo });
    const invoiceNote = this.cancelInvoiceNote(sale.invoice);

    this.confirm.confirmCancel(() => this.api.cancelSale(sale.id, { id: sale.id, reason: null }), {
      header: this.t('sale.cancelTitle'),
      // On a line of its own: the confirm dialog keeps line breaks.
      message: invoiceNote ? [confirmation, invoiceNote].join('\n\n') : confirmation,
      successMessage: this.t('sale.cancelled'),
      acceptLabel: this.t('sale.cancelAccept'),
      onSuccess: () => this.resource.reload(),
    });
  }

  /**
   * What the cancel confirm says of the fiş's invoice, in the mode it was issued in — or nothing, where the
   * fiş has none that went out: one PayFlex refused is no invoice.
   */
  private cancelInvoiceNote(invoice: SaleInvoiceBadgeDto | null): string | null {
    if (!invoice?.status || isUnresolved(invoice.status)) return null;

    return this.t(`sale.cancelInvoiceNote.${invoice.mode}`, {
      number: invoice.invoiceNumber ?? this.t('invoicing.noNumberYet'),
    });
  }
}
