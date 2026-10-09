import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { SettlementUnit } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SettlementPipe } from '@shared/money';
import { TableModule } from 'primeng/table';
import { InGold } from '../in-gold/in-gold';

/** One line of money: what it is, how much, and its has at today's rate. */
export interface MoneyLine {
  readonly key: string;
  /** The glyph and its tone, as whole class names — `pi-money-bill text-tender-cash`. */
  readonly icon: string;
  readonly label: string;
  /** Where the label goes, when it is a link — a bank account's ledger. */
  readonly link: readonly (string | number)[] | null;
  readonly currency: SettlementUnit;
  readonly amount: number;
  /** Has altın at today's rate; `null` when no rate could value it. */
  readonly fineGoldGrams: number | null;
}

/**
 * Money a card holds, as a table: one row per currency or account, its amount, and its has at today's
 * rate in a column of its own.
 *
 * <p>The drawers' cash, the envelopes' and the bank accounts are all the same three things, so they are
 * drawn once. A card too narrow for a column apiece (a phone) puts the has under the amount, where it
 * used to sit; the cut follows the card's own width.</p>
 *
 * <p><b>A nought is muted rather than missing</b>, so the accounts holding something are the ones in
 * full contrast — and no has under a nought, which would say nothing. An account nothing has reached
 * keeps its row: "the money did not land here" is an answer.</p>
 */
@Component({
  selector: 'app-money-table',
  imports: [InGold, RouterLink, SettlementPipe, TableModule],
  host: { class: 'block' },
  templateUrl: './money-table.html',
})
export class MoneyTable {
  protected readonly t = injectT();

  readonly lines = input.required<MoneyLine[]>();

  /** What the first column is called — "Para birimi" for cash, "Hesap" for a bank. */
  readonly heading = input.required<string>();
}
