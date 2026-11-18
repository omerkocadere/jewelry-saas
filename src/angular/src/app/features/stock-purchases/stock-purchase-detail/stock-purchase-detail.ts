import { DatePipe } from '@angular/common';
import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { Component, computed, inject, input, LOCALE_ID, numberAttribute } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import type { StockPurchaseLineDto } from '@core/api/models';
import { StockPurchasesService } from '@core/api/stock-purchases/stock-purchases.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore, SessionStore } from '@core/state';
import { ConfirmDialogHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { formatFine, formatGrams, formatMoney, formatRate, isMetalUnit } from '@shared/money';
import { CardHeader, EmptyState, LoadError, PageHeader } from '@shared/ui';
import { getKaratLabel } from '@shared/utils/product-helpers';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { typedLabourOf } from '../labour';
import { PurchaseTotals } from '../purchase-totals/purchase-totals';

/** The most a cancellation's reason may be — `CancelStockPurchaseCommandValidator`. */
const REASON_MAX_LENGTH = 500;

/** One line as the page prints it, spelled once per fetch rather than per change detection. */
interface LineRow {
  readonly id: number;
  /** `14K (585)`. */
  readonly purity: string;
  /** `1.200,00 gr`. */
  readonly grams: string;
  readonly pieceCount: number | null;
  /** The labour as it was quoted: `40 milyem`, or `$3.00 / gr`. */
  readonly labour: string;
  /** The fine gold in the goods themselves: `702,000 has`. */
  readonly fine: string;
  /** What the labour came to for the whole line, in its own unit: `48,000 has`, `$3,600.00`. */
  readonly labourAmount: string;
  readonly description: string | null;
  /** The phone's last line — `12 adet · bilezik` — or null when neither was given. */
  readonly note: string | null;
}

/**
 * One purchase of goods by weight: who it was bought from, where the goods went, the lines it was
 * made of, and what it owes for them.
 *
 * <p><b>A line reads back the way it was typed.</b> Labour quoted in milyem is stored as a fraction
 * and printed whole again — "40 milyem", never 0,04 — and labour quoted in money keeps its currency
 * and says it is a gram's worth. The has of the goods and the labour of the whole line sit beside
 * it, because those two are what the supplier's account was debited with.</p>
 *
 * <p><b>Never edited, only cancelled.</b> Cancelling takes the grams back out of the drawer and the
 * debt off the supplier's account. The server refuses while the drawer no longer holds the goods —
 * they were labelled, moved or sold since — and says so in the reader's language; that refusal is
 * the interceptor's to show, and nothing here catches it.</p>
 */
@Component({
  selector: 'app-stock-purchase-detail',
  imports: [
    ButtonDirective,
    Card,
    CardHeader,
    DatePipe,
    EmptyState,
    LoadError,
    Message,
    PageHeader,
    PurchaseTotals,
    RouterLink,
    Skeleton,
    TableModule,
    Tag,
  ],
  templateUrl: './stock-purchase-detail.html',
})
export class StockPurchaseDetail {
  private readonly api = inject(StockPurchasesService);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly locale = inject(LOCALE_ID);
  private readonly session = inject(SessionStore);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  /** From the route. `numberAttribute` because a route param arrives as a string. */
  readonly id = input.required({ transform: numberAttribute });

  // Toast suppressed: the template shows a failure inline — a missing purchase as its own panel, any
  // other failure with a retry — and without this the same failure would reach the user twice.
  private readonly resource = rxResource({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => this.api.getStockPurchaseById(params.id, suppressErrors()),
  });

  protected readonly purchase = valueOr(this.resource, null);
  protected readonly isLoading = this.resource.isLoading;

  /**
   * The purchase is not there: no such number, another tenant's, or one this account may not read —
   * the server answers all three alike. Retrying cannot help, so it gets the way back to the list
   * instead of the retry every other failure gets.
   */
  protected readonly isNotFound = computed(() => {
    const error = this.resource.error();

    return error instanceof HttpErrorResponse && error.status === HttpStatusCode.NotFound;
  });

  protected readonly isError = computed(
    () => this.resource.status() === 'error' && !this.isNotFound(),
  );

  protected reload(): void {
    this.resource.reload();
  }

  /**
   * Where the goods went and who took them in. Undefined until the purchase lands, so the header
   * does not print a lone separator while loading.
   */
  protected readonly headerSubtitle = computed(() => {
    const p = this.purchase();

    return p ? `${p.vaultName} · ${p.recordedByFullName}` : undefined;
  });

  /** The lines as the page prints them. */
  protected readonly lines = computed<LineRow[]>(() =>
    (this.purchase()?.lines ?? []).map((line) => {
      const pieces =
        line.pieceCount === null ? null : `${line.pieceCount} ${this.t('common.pieceUnit')}`;

      return {
        id: line.id,
        purity: getKaratLabel(line.purity),
        grams: `${formatGrams(line.grams, this.locale)} ${this.t('valuable.grams')}`,
        pieceCount: line.pieceCount,
        labour: this.labourAsQuoted(line),
        fine: formatFine(line.fineGrams, 'PureGoldGram', this.locale, this.t),
        labourAmount: isMetalUnit(line.labourUnit)
          ? formatFine(line.labourAmount, line.labourUnit, this.locale, this.t)
          : formatMoney(line.labourAmount, this.locale, line.labourUnit),
        description: line.description,
        note: [pieces, line.description].filter(Boolean).join(' · ') || null,
      };
    }),
  );

  /**
   * A line's labour the way it was said across the counter.
   *
   * <p>Money goes through `formatRate`, not the two decimals of a price: a rate keeps four, and
   * 2,4975 printed as 2,50 is not what the tenant agreed to pay.</p>
   */
  private labourAsQuoted({ labourRate, labourUnit }: StockPurchaseLineDto): string {
    return isMetalUnit(labourUnit)
      ? this.t('stockPurchase.labourInMilyem', { milyem: typedLabourOf(labourRate, labourUnit) })
      : this.t('stockPurchase.labourPerGram', {
          rate: formatRate(labourRate, this.locale, labourUnit),
        });
  }

  /**
   * Cancelling reverses a drawer and a supplier's account — the same roles that may record a
   * purchase, which is the line the endpoint's policy draws. Hiding the button is an honest UI,
   * never the boundary.
   */
  protected readonly canCancel = computed(
    () => this.session.canManageStore() && this.purchase()?.status === 'Completed',
  );

  /**
   * Reverses the purchase, behind a confirmation that may be given a reason.
   *
   * <p>Through `ConfirmDialogHelper`, which owns the dialog, the in-flight lock and the success
   * toast, and subscribes from the root — so the write outlives this page if the user leaves
   * mid-request. A refusal keeps the dialog open and surfaces through the interceptor as everywhere
   * else; this method holds no state of its own.</p>
   *
   * <p>The reason is the description every reversing line carries, on the drawer's history and on
   * the supplier's statement alike. Optional: left empty, the lines say only what they reverse.</p>
   */
  protected cancel(): void {
    const purchase = this.purchase();
    if (!purchase) return;

    this.confirm.confirmCancel(
      (reason) => this.api.cancelStockPurchase(purchase.id, { id: purchase.id, reason }),
      {
        header: this.t('stockPurchase.cancelTitle'),
        message: this.t('stockPurchase.cancelConfirm', { number: purchase.number }),
        successMessage: this.t('stockPurchase.cancelled'),
        acceptLabel: this.t('stockPurchase.cancelAccept'),
        reason: { label: this.t('stockPurchase.cancelReason'), maxLength: REASON_MAX_LENGTH },
        onSuccess: () => this.resource.reload(),
      },
    );
  }
}
