import { DatePipe, DOCUMENT } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, numberAttribute } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { SalesService } from '@core/api/sales/sales.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { FineGramPipe, formatFineGrams, formatMoney, SettlementPipe } from '@shared/money';
import { Explain, GuideDrawer, LoadError, PageHeader, whatsappUrl } from '@shared/ui';
import { SaleMovements } from '../shared/sale-movements/sale-movements';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';

/**
 * One fiş, its movements, and the two things that may still happen to it.
 *
 * <p><b>The two baskets are now one list, and the distinction they existed to draw is still drawn.</b>
 * This screen used to keep "what left" and "what arrived" in separate cards, on the reasoning that
 * merging them would lose that difference. What replaced them keeps it on every row instead — a
 * two-letter code (AS is a sale, NG and HG are receipts), an arrow and a tone — and the totals block
 * below is untouched, so the residual is still items minus tenders at a glance.</p>
 *
 * <p>What the split could not show is why the change was asked for: one fiş carries two independent
 * sources of profit — the ring, and the hurda taken under the shop's own milyem — and reading them
 * off two separate cards means adding them up by eye. The rows now sit in the order the conversation
 * went in, each with what it earned. See {@link SaleMovements}.</p>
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
    Explain,
    FineGramPipe,
    GuideDrawer,
    LoadError,
    Message,
    PageHeader,
    RouterLink,
    SaleMovements,
    SettlementPipe,
    Skeleton,
    Tag,
    Card,
  ],
  templateUrl: './sale-detail.html',
})
export class SaleDetail {
  private readonly api = inject(SalesService);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly document = inject(DOCUMENT);
  private readonly locale = inject(LOCALE_ID);
  protected readonly session = inject(SessionStore);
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
  /**
   * The milyem this fiş kept and has not earned — or null when there is nothing to say.
   *
   * <p><b>Read off the document, not recomputed here.</b> It was briefly folded on the client from
   * the tenders' own figures, which worked and was still wrong: the same rule in two languages
   * eventually disagrees, and the disagreement would be a number the shop could not reconcile
   * against its own reports. The server seals it at write time like every other figure on this card.</p>
   *
   * <p>Null rather than zero at zero: a fiş that took in no metal past its own standard kept nothing,
   * and a row reading "0,000" would be a sentence about nothing under the one figure this card
   * exists for. Withheld from a reader who may not see the profit — it is the metal measured against
   * what the shop paid for it.</p>
   */
  protected readonly finenessSurplus = computed(() => {
    if (!this.showsProfit()) return null;

    const gap = this.sale()?.finenessSurplusPureGold ?? null;

    // Half of the last displayed digit: nothing that would print as 0,000 is shown.
    return gap === null || Math.abs(gap) < 0.0005 ? null : gap;
  });

  protected readonly shopName = computed(() => this.session.user()?.tenantName ?? '');

  /** Undefined until the fiş lands, so the header does not print a lone separator while loading. */
  protected readonly headerSubtitle = computed(() => {
    const s = this.sale();

    return s ? `${s.vaultName} · ${s.sellerFullName}` : undefined;
  });

  /**
   * Cancelling reverses drawer movements and a customer's debt, so it is a supervisor's call — the
   * same line the endpoint's policy draws. Hiding the button is an honest UI, never the boundary.
   */
  protected readonly canCancel = computed(
    () => this.session.canManageStore() && this.sale()?.status === 'Completed',
  );

  /**
   * Whether the fiş shows what it earned.
   *
   * <p>Mirrors the server exactly: `GetSaleByIdQuery` withholds every profit figure from anyone who
   * is not an admin, so a store staff's payload carries nulls and this flag only stops the column
   * heading being drawn over them. Hiding it here is an honest UI; the endpoint is the boundary.</p>
   */
  protected readonly showsProfit = this.session.canSeeEarnings;

  /**
   * The guide's topics, in reading order.
   *
   * <p>The earnings and milyem sections explain figures a seller's payload does not carry — see
   * `SaleConfidentiality` — so they are left out rather than describing a column that is not there.</p>
   */
  protected readonly guideSections = computed(() =>
    this.showsProfit() ? ['twoBaskets', 'earnings', 'milyem'] : ['twoBaskets'],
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
