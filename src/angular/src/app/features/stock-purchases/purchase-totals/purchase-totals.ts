import { Component, input } from '@angular/core';
import type { CurrentAccountBalanceDto, StockPurchaseDebtDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { CounterpartyStanding } from '@shared/counterparties/counterparty-standing/counterparty-standing';
import { FinePipe, GramPipe, SettlementPipe } from '@shared/money';

/**
 * What a purchase comes to: the weight taken in, the has in it, and the amount it put on the
 * supplier's account.
 *
 * <p>One shape for the two places that say it — the summary under the lines while a purchase is
 * typed, and the recorded purchase's own page — so the figures a jeweler checked before saving are
 * laid out exactly as the ones they read back after.</p>
 *
 * <p><b>Each amount is named by its register.</b> The has is owed in grams and so is the weight above
 * it; "750,00 gr" under "1.200,00 gr" with nothing beside either reads as two weights. And labour
 * quoted in money is a second amount, never folded into the first: no rate was agreed to convert it.</p>
 *
 * <p><b>The amount is the purchase's; the standing is the account's.</b> A payment is matched to no
 * purchase, so what a purchase came to never changes — it is headed "amount", not "debt", which after a
 * payment would be a claim the ledger does not make. Where the supplier stands now is shown apart, and
 * only where a caller hands it over: the recorded purchase's page does; the dialog does not, because
 * the supplier picker beside it already prints it.</p>
 */
@Component({
  selector: 'app-purchase-totals',
  imports: [CounterpartyStanding, FinePipe, GramPipe, SettlementPipe],
  templateUrl: './purchase-totals.html',
})
export class PurchaseTotals {
  protected readonly t = injectT();

  readonly grams = input.required<number>();
  readonly fineGrams = input.required<number>();
  readonly debts = input.required<readonly StockPurchaseDebtDto[]>();

  /** The supplier's open balances today; `null` leaves the section out. An empty list is a square account. */
  readonly standing = input<readonly CurrentAccountBalanceDto[] | null>(null);
}
