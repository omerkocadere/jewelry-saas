import { DatePipe, DecimalPipe, DOCUMENT } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, numberAttribute } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import type { DisplayCurrency, ValuableRefDto } from '@core/api/models';
import { SalesService } from '@core/api/sales/sales.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { formatFineGrams, formatMoney, SettlementPipe } from '@shared/money';
import { LoadError, PageHeader, whatsappUrl } from '@shared/ui';
import { isPricedAtPar, ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';

/**
 * One basket row, with every decision already made.
 *
 * <p>The template renders this and decides nothing. Whether a multiplication is worth printing, what
 * a line is called, which trailing notes it carries — three different rules, and a template holding
 * them would state each one twice, once per basket, and the two copies would drift.</p>
 */
interface SaleLineView {
  readonly id: number;
  readonly label: string;
  /** The substance under a tender's instrument — "Kart · Türk Lirası". Null on an item row. */
  readonly sublabel: string | null;
  readonly amount: number;
  /** `quantity × price`, or null when that product could only ever be the amount itself. */
  readonly unit: { readonly quantity: number; readonly price: number } | null;
  /** Fine gold on the line, in grams; null when the line carries none. */
  readonly pureGold: number | null;
  /** Taksit and bank name — plain text, printed after the unit price. */
  readonly notes: readonly string[];
  /** What the shop keeps after a commission it bore; null when it equals the line amount. */
  readonly netAmount: number | null;
  /**
   * What the terminal was charged, printed only when it is not the line.
   *
   * <p>The customer's copy has to state it: on a customer-borne card the slip was larger than the
   * goods, and until this existed the fiş said ₺1.000 while their statement said ₺1.025,64 with
   * nothing on either document explaining the gap.</p>
   */
  readonly chargedAmount: number | null;
  /**
   * The rate, and only where the customer paid it.
   *
   * <p>A commission the <b>shop</b> bore is the shop's cost of taking a card. It is on the fiş as a
   * net figure for the shop's own copy, but the percentage behind it is nobody else's business and
   * printing it on a customer's receipt volunteers the shop's banking terms.</p>
   */
  readonly customerCommissionRate: number | null;
}

/** One of the two baskets, ready to render. */
interface BasketView {
  readonly key: 'items' | 'tenders';
  readonly title: string;
  readonly total: number;
  readonly emptyMessage: string;
  readonly lines: readonly SaleLineView[];
}

/**
 * One fiş, both baskets, and the two things that may still happen to it.
 *
 * <p>The two baskets stay apart at every width. Merging them into one list of "movements" would lose
 * the only distinction the document exists to record — what left and what arrived — and the residual
 * under them would stop being derivable by eye.</p>
 *
 * <p><b>This screen is also the printed fiş.</b> There is no server-rendered PDF: the labels here
 * come from {@link ValuableNamer}, the i18n catalog and the locale's own number formatting, and a
 * second renderer on the server would have to reproduce all three and would drift from this one the
 * first time a coin was renamed. `styles/print.css` drops the shell and forces black on white; what
 * the customer gets on paper is what the jeweler is looking at.</p>
 */
@Component({
  selector: 'app-sale-detail',
  imports: [
    ButtonDirective,
    DatePipe,
    DecimalPipe,
    LoadError,
    Message,
    PageHeader,
    RouterLink,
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
  protected readonly session = inject(SessionStore);
  protected readonly namer = inject(ValuableNamer);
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

  /** The shop's own name, off the session profile — the heading on the page the customer keeps. */
  protected readonly shopName = computed(() => this.session.user()?.tenantName ?? '');

  /**
   * Cancelling reverses drawer movements and a customer's debt, so it is a supervisor's call — the
   * same line the endpoint's policy draws. Hiding the button is an honest UI, never the boundary.
   */
  protected readonly canCancel = computed(
    () => this.session.canManageStore() && this.sale()?.status === 'Completed',
  );

  /**
   * Who owes whom, in words.
   *
   * <p>The figure carries its own sign and the screen colours it, but colour is the one thing a
   * printed page loses — and this is the number the customer came for. Null when the fiş settled:
   * "nothing outstanding" is better said by the row not being there.</p>
   */
  protected readonly residualDirection = computed(() => {
    const amount = this.sale()?.currentAccountAmount ?? 0;
    if (amount > 0) return this.t('sale.customerOwes');
    if (amount < 0) return this.t('sale.shopOwes');

    return null;
  });

  /**
   * The residual as it was actually written to the ledger, when that was not the document's money.
   *
   * <p>A fiş whose debt was agreed in grams says so here — the lira figure above it is what the
   * goods came to, not what the customer owes. Without this line the two are indistinguishable on
   * the page, and the customer settles the wrong one.</p>
   */
  protected readonly metalResidual = computed(() => {
    const s = this.sale();
    if (!s || s.currentAccountAmount === 0) return null;

    const unit = s.currentAccountUnit;
    if (unit !== 'PureGoldGram' && unit !== 'PureSilverGram') return null;

    return { unit, amount: s.currentAccountUnitAmount, rate: s.currentAccountRate };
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
    if (!s?.customerPhoneNumber) return null;

    const phone = s.customerPhoneNumber;

    const lines = [
      `${this.shopName()} — ${this.t('sale.documentNo')}: ${s.documentNo}`,
      `${this.t('sale.itemsTotal')}: ${formatMoney(s.itemsTotal, this.locale, s.currency)}`,
      `${this.t('sale.tendersTotal')}: ${formatMoney(s.tendersTotal, this.locale, s.currency)}`,
    ];

    const direction = this.residualDirection();
    if (direction) {
      const metal = this.metalResidual();
      const residual = metal
        ? `${formatFineGrams(metal.amount, this.locale)} ${this.t('valuable.grams')}`
        : formatMoney(s.currentAccountAmount, this.locale, s.currency);

      lines.push(`${this.t('sale.remaining')}: ${residual} (${direction})`);
    }

    return whatsappUrl(phone, lines.join('\n'));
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
   * The two baskets, in the order the counter fills them.
   *
   * <p>Rendered by one loop rather than two near-identical blocks: what left and what arrived differ
   * in what they contain, never in how a row is drawn, and a second copy of the markup is a second
   * place to forget a currency symbol.</p>
   */
  protected readonly baskets = computed<BasketView[]>(() => {
    const sale = this.sale();
    if (!sale) return [];

    return [
      {
        key: 'items',
        title: this.t('sale.itemsBasket'),
        total: sale.itemsTotal,
        emptyMessage: this.t('sale.itemsEmpty'),
        lines: sale.items.map((item) => ({
          id: item.id,
          // A product carries no valuable; its snapshot columns name it instead.
          label: item.asset
            ? this.namer.label(item.asset)
            : item.productName
              ? `${item.productCode} · ${item.productName}`
              : (item.productCode ?? ''),
          sublabel: null,
          amount: item.lineTotal,
          // A Product row is one physical piece — its quantity is fixed at 1, so the × would only
          // repeat the amount beside it.
          unit:
            item.productId !== null
              ? null
              : this.unitOf(item.asset, item.quantity, item.unitPrice, sale.currency),
          pureGold: item.pureGoldGrams > 0 ? item.pureGoldGrams : null,
          notes: [],
          // A sell-side line has no bank between it and the money — all three are card facts.
          netAmount: null,
          chargedAmount: null,
          customerCommissionRate: null,
        })),
      },
      {
        key: 'tenders',
        title: this.t('sale.tendersBasket'),
        total: sale.tendersTotal,
        emptyMessage: this.t('sale.tendersEmpty'),
        lines: sale.tenders.map((tender) => ({
          id: tender.id,
          // Two axes, both printed: the instrument the seller pressed, then what it is made of.
          label: this.t(`sale.tenderKind.${tender.tenderKind}`),
          sublabel: this.namer.label(tender.asset),
          amount: tender.lineAmount,
          unit: this.unitOf(tender.asset, tender.quantity, tender.unitPrice, sale.currency),
          pureGold: tender.pureGoldGrams > 0 ? tender.pureGoldGrams : null,
          notes: [
            ...(tender.instalments && tender.instalments > 1
              ? [`${tender.instalments} ${this.t('sale.instalmentsShort')}`]
              : []),
            ...(tender.bankAccountName ? [tender.bankAccountName] : []),
          ],
          // Each only when it differs from the line: on any other tender they would be the same
          // number printed two and three times.
          netAmount: tender.netAmount !== tender.lineAmount ? tender.netAmount : null,
          // Gated on the instrument, not only on the figures. "Karta çekilecek" is a card fact, and
          // a cash row is never the place to print one whatever the column happens to hold.
          chargedAmount:
            tender.tenderKind === 'CreditCard' && tender.chargedAmount !== tender.lineAmount
              ? tender.chargedAmount
              : null,
          customerCommissionRate:
            tender.commissionBearer === 'Customer' ? tender.commissionRate : null,
        })),
      },
    ];
  });

  /**
   * `quantity × price`, or null when that multiplication says nothing the amount does not.
   *
   * <p><b>Money in the document's own currency has no rate against itself.</b> The field could only
   * ever read 1,00 — the POS dialog hides it for exactly that reason, and a fiş that printed it
   * would disagree with the screen that produced it. Foreign cash keeps it: "doları 41'den aldım"
   * is the entire content of that line.</p>
   */
  private unitOf(
    asset: ValuableRefDto | null,
    quantity: number,
    price: number,
    currency: DisplayCurrency,
  ): { quantity: number; price: number } | null {
    // The shared rule, not a second spelling of it: `pos-screen.rateOf` asks the same question about
    // the same rows, and a lira that is "at par" on the basket but not on the receipt is the one
    // disagreement this fiş must never show.
    const atPar = asset !== null && isPricedAtPar(asset.kind, asset.currency, currency);

    return atPar ? null : { quantity, price };
  }

  /**
   * Reverses the fiş, behind a confirmation.
   *
   * Through `ConfirmDialogHelper`, which owns the dialog, the in-flight lock and the success toast —
   * so a refusal (a drawer that has already spent what the fiş put into it) surfaces through the
   * interceptor exactly as everywhere else, and this method holds no state of its own.
   */
  protected cancel(): void {
    const sale = this.sale();
    if (!sale) return;

    this.confirm.confirmAction(() => this.api.cancelSale(sale.id, { id: sale.id, reason: null }), {
      header: this.t('sale.cancelTitle'),
      message: this.t('sale.cancelConfirm', { documentNo: sale.documentNo }),
      successMessage: this.t('sale.cancelled'),
      severity: 'error',
      acceptLabel: this.t('sale.cancelAccept'),
      acceptIcon: 'pi pi-times-circle',
      acceptSeverity: 'danger',
      onSuccess: () => this.resource.reload(),
    });
  }
}
