import { DatePipe, DecimalPipe, DOCUMENT } from '@angular/common';
import { Component, computed, inject, input, numberAttribute, LOCALE_ID } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { SalesService } from '@core/api/sales/sales.service';
import { CustomersService } from '@core/api/customers/customers.service';
import type { SaleItemDto, SaleTenderDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/ui';
import { SessionStore } from '@core/state';
import { PageHeader, whatsappUrl } from '@shared/ui';
import { SettlementPipe } from '@shared/valuables/settlement';
import { ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';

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
    DatePipe,
    DecimalPipe,
    RouterLink,
    ButtonDirective,
    Message,
    Skeleton,
    Tag,
    PageHeader,
    SettlementPipe,
  ],
  templateUrl: './sale-detail.html',
})
export class SaleDetail {
  private readonly api = inject(SalesService);
  private readonly customers = inject(CustomersService);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly document = inject(DOCUMENT);
  private readonly locale = inject(LOCALE_ID);
  protected readonly session = inject(SessionStore);
  protected readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  /** From the route. `numberAttribute` because a route param arrives as a string. */
  readonly id = input.required({ transform: numberAttribute });

  private readonly resource = rxResource({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => this.api.getSaleById(params.id),
  });

  protected readonly sale = computed(() => this.resource.value() ?? null);
  protected readonly isLoading = computed(() => this.resource.isLoading());
  protected readonly isError = computed(() => this.resource.status() === 'error');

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

  /** The customer's number, for the WhatsApp hand-off. Fetched only once there is one to fetch. */
  private readonly customerResource = rxResource({
    params: () => {
      const id = this.sale()?.customerId;

      return id ? { id } : undefined;
    },
    stream: ({ params }) => this.customers.getCustomerById(params.id),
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
    const phone = this.customerResource.value()?.phoneNumber;
    if (!s || !phone) return null;

    const lines = [
      `${this.shopName()} — ${this.t('sale.documentNo')}: ${s.documentNo}`,
      `${this.t('sale.itemsTotal')}: ${this.money(s.itemsTotal, s.currency)}`,
      `${this.t('sale.tendersTotal')}: ${this.money(s.tendersTotal, s.currency)}`,
    ];

    const direction = this.residualDirection();
    if (direction) {
      const metal = this.metalResidual();
      const residual = metal
        ? `${this.decimal(metal.amount, 2, 3)} ${this.t('valuable.grams')}`
        : this.money(s.currentAccountAmount, s.currency);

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

  /** A product line has no valuable; the snapshot columns name it instead. */
  protected itemLabel(item: SaleItemDto): string {
    if (item.asset) return this.namer.label(item.asset);

    return item.productName
      ? `${item.productCode} · ${item.productName}`
      : (item.productCode ?? '');
  }

  protected tenderLabel(tender: SaleTenderDto): string {
    return this.namer.label(tender.asset);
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

  // ── Formatting for the WhatsApp text ─────────────────────────────────
  //
  // The template pipes cannot reach a string, so these two mirror them. `Intl` directly rather than
  // Angular's `formatCurrency`, which needs a symbol table this file has no business carrying.
  private money(value: number, currency: string): string {
    return new Intl.NumberFormat(this.locale, {
      style: 'currency',
      currency,
      currencyDisplay: 'narrowSymbol',
    }).format(value);
  }

  private decimal(value: number, min: number, max: number): string {
    return new Intl.NumberFormat(this.locale, {
      minimumFractionDigits: min,
      maximumFractionDigits: max,
    }).format(value);
  }
}
