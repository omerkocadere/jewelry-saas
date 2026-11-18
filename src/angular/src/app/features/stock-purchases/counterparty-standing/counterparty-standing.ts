import { Component, input } from '@angular/core';
import type { CurrentAccountBalanceDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import {
  balanceDirection,
  balanceToneClass,
  SettlementPipe,
  type BalanceDirection,
} from '@shared/money';

/** Each direction as a line here starts: the words come first, the figure after them. */
const WORDING: Record<BalanceDirection, string> = {
  owedToUs: 'currentAccount.counterpartyOwes',
  owedByUs: 'currentAccount.tenantOwes',
};

/**
 * Where an account stands, in words: who owes whom, in which unit — or "Bakiye yok" when it is square.
 *
 * <p><b>Words and colour, never colour alone.</b> The balance rule colours what the other side owes us
 * (red, the one the tenant acts on) apart from what we owe them (green) — the same tones the cari list
 * draws — and the words say which is which, so a screen read in a bad light or by someone who cannot
 * tell the two apart still says it. The figure is unsigned: the word is the direction, and a "−" beside
 * "Biz borçluyuz" would say it twice.</p>
 *
 * <p><b>One line a register</b>, never a sum: a gram debt is not closed by lira, and the ledger keeps
 * them apart (<c>docs/pos/COUNTERPARTY-CURRENT-ACCOUNT.md</c>, "never sum across units"). Open balances
 * only — settled registers are absent from the input, and an empty input is a square account.</p>
 *
 * <p>Sits inline and wraps; the parent decides where it goes and how large it reads.</p>
 */
@Component({
  selector: 'app-counterparty-standing',
  host: { class: 'flex flex-wrap gap-x-3' },
  imports: [SettlementPipe],
  templateUrl: './counterparty-standing.html',
})
export class CounterpartyStanding {
  protected readonly t = injectT();

  /** The account's open balances, negative where the tenant owes. */
  readonly balances = input.required<readonly CurrentAccountBalanceDto[]>();

  protected readonly tone = balanceToneClass;

  protected wording(balance: number): string {
    return this.t(WORDING[balanceDirection(balance)]);
  }
}
