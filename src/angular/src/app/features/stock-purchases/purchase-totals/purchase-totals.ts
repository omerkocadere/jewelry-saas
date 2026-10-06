import { Component, input } from '@angular/core';
import type { StockPurchaseDebtDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FinePipe, GramPipe, SettlementPipe } from '@shared/money';

/**
 * What a purchase comes to: the weight taken in, the has in it, and what it owes.
 *
 * <p>One shape for the two places that say it — the summary under the lines while a purchase is
 * typed, and the recorded purchase's own page — so the figures a jeweler checked before saving are
 * laid out exactly as the ones they read back after.</p>
 *
 * <p><b>Each debt is named by its register.</b> The has is owed in grams and so is the weight above
 * it; "750,00 gr" under "1.200,00 gr" with nothing beside either reads as two weights. And labour
 * quoted in money is a second debt, never folded into the first: no rate was agreed to convert it.</p>
 */
@Component({
  selector: 'app-purchase-totals',
  imports: [FinePipe, GramPipe, SettlementPipe],
  templateUrl: './purchase-totals.html',
})
export class PurchaseTotals {
  protected readonly t = injectT();

  readonly grams = input.required<number>();
  readonly fineGrams = input.required<number>();
  readonly debts = input.required<readonly StockPurchaseDebtDto[]>();
}
