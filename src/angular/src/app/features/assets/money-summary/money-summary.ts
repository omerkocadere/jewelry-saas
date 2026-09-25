import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { BankBalanceDto, CashBalanceDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SettlementPipe } from '@shared/money';
import { Explain } from '@shared/ui';
import { Card } from 'primeng/card';

/**
 * The shop's money: what is in the drawers and what is at the bank, on one card and never added.
 *
 * <p><b>Two places, never one figure.</b> Both are the shop's money — that is why an account is a vault
 * at all — but one you open and count and the other you read off a statement, and one figure over both
 * is one no morning count can agree with.</p>
 *
 * <p><b>The drawers by currency, the bank by account.</b> Each çekmece already has a card of its own on
 * the Kasa screen, so here the drawers are one line per currency — lira and dollars share no scale. A
 * statement is per account, so the bank is one line per account, each a link to that account's ledger,
 * and an account nothing has reached stays listed: "the money did not land here" is an answer.</p>
 */
@Component({
  selector: 'app-money-summary',
  imports: [Card, Explain, RouterLink, SettlementPipe],
  templateUrl: './money-summary.html',
})
export class MoneySummary {
  protected readonly t = injectT();

  readonly cash = input.required<readonly CashBalanceDto[]>();
  readonly bank = input.required<readonly BankBalanceDto[]>();
}
