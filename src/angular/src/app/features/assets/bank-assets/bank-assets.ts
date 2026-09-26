import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { BankBalanceDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FinePipe, SettlementPipe } from '@shared/money';
import { Explain } from '@shared/ui';
import { Card } from 'primeng/card';
import { InGold } from '../in-gold/in-gold';

/**
 * Bankada — the shop's money at its accounts, one line per account.
 *
 * <p><b>The account is the unit, not the currency.</b> A statement is per account, so the jeweler wants
 * to know <i>which</i> bank. Each line is a link to that account's ledger — this admin screen is where an
 * account's ledger is reached from — and an account nothing has reached keeps its line: "the money did
 * not land here" is an answer.</p>
 *
 * <p><b>Apart from the drawers' cash on purpose.</b> One you open and count, the other you read off a
 * statement, and one lira figure over both is one no morning count can agree with. The heading's has is
 * a valuation at today's rate, so it is written with "≈" — the Kasada card's metal total is not.</p>
 */
@Component({
  selector: 'app-bank-assets',
  imports: [Card, Explain, FinePipe, InGold, RouterLink, SettlementPipe],
  templateUrl: './bank-assets.html',
})
export class BankAssets {
  protected readonly t = injectT();

  readonly accounts = input.required<readonly BankBalanceDto[]>();

  /** What the accounts hold together, in has at today's rate. */
  readonly inGold = input.required<number>();

  /**
   * Whether every account holding money could be valued. The heading's has leaves out an account no
   * rate could price — a dollar account on a day the feed has no dollar — and must then say so rather
   * than read as the whole, as the Kasada card does. An account at nought needs no rate.
   */
  protected readonly isComplete = computed(() =>
    this.accounts().every((account) => account.amount === 0 || account.fineGoldGrams !== null),
  );
}
