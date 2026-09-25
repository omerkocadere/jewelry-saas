import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { DisplayCurrency, MoneyFlowDto, TenderTotalDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SettlementPipe } from '@shared/money';
import { EmptyState, Explain } from '@shared/ui';
import { kindLabelKey } from '@shared/valuables/valuable';
import { tenderIcon, tenderTone } from '../../shared/sale-draft';
import { Card } from 'primeng/card';

/**
 * ⭐ The lira half of a day: what the shop was paid, what it handed over, and how.
 *
 * <p><b>Money is separated from metal before either is split by direction.</b> The screen used to
 * report the two sides of a fiş — what the drawer gave, what it took — and a purchase fills those the
 * other way round from a sale. A day of one ring sold for ₺42.000 and one hurda bought for ₺60.000
 * came back as "Satış ₺102.000 · Tahsilat ₺102.000": two totals each holding a sale and a purchase,
 * and each holding lira added to metal. Neither figure had happened.</p>
 *
 * <p><b>Only the receiving side carries a breakdown, and that asymmetry is the truth.</b> Money
 * arrives three ways and the split decides a reconciliation: a card total pooling three terminals
 * cannot be checked against any one bank's statement. Money leaves the drawer one way, so the paid
 * side carries a single row rather than a list.</p>
 *
 * <p><b>That row is drawn all the same, and it earns its place on the count.</b> The side was left
 * bare on the reasoning that a row under it would repeat the figure above — the figure would, and
 * the count beside it would not: one hurda paid ₺60.000 and three paid ₺20.000 each read
 * identically without it. The shop owner read the gap as something missing, which was the second
 * reason.</p>
 *
 * <p>375 px: every row is label-left, figure-right, with the secondary figures stacked under the
 * primary rather than strung beside it — on a store-borne card there are three, and three money
 * spans on one line wrap into each other at the only width this is read at.</p>
 */
@Component({
  selector: 'app-money-flow',
  imports: [EmptyState, Explain, RouterLink, SettlementPipe, Card],
  templateUrl: './money-flow.html',
})
export class MoneyFlow {
  protected readonly t = injectT();

  /** Icon and colour by instrument, shared with the POS baskets so a rail reads the same everywhere. */
  protected readonly icon = tenderIcon;
  protected readonly tone = tenderTone;
  protected readonly labelKey = kindLabelKey;

  readonly money = input.required<MoneyFlowDto>();

  /** The money every figure is read in — the server's own answer, never re-derived. */
  readonly currency = input.required<DisplayCurrency>();

  /**
   * The two directions, as one list the template walks — the shape `goods-flow` uses, for its reason.
   *
   * <p><b>The paid side is a `TenderTotalDto` like any other.</b> Money leaves the drawer one way, so
   * it is a list of exactly one row rather than a second block of markup: `charged` and `net` equal
   * its amount and it names no bank, which is precisely how the row already says "nothing to add" for
   * a cash line on the receiving side. Written as two copies, one of them quietly stops printing a
   * figure the other gained.</p>
   */
  protected readonly sides = computed(() => {
    const money = this.money();
    const paid = money.paid;

    return [
      {
        key: 'received',
        label: this.t('daySummary.moneyReceived'),
        total: money.received.amount,
        rows: money.received.byInstrument,
      },
      {
        key: 'paid',
        label: this.t('daySummary.moneyPaid'),
        total: paid.amount,
        rows:
          paid.lineCount > 0
            ? [
                {
                  tenderKind: 'Cash',
                  lineCount: paid.lineCount,
                  amount: paid.amount,
                  charged: paid.amount,
                  net: paid.amount,
                  byBank: [],
                } satisfies TenderTotalDto,
              ]
            : [],
      },
    ];
  });

  /**
   * Whether any money moved at all.
   *
   * <p>A barter day — hurda in, sarrafiye out, nothing paid — is a real day and this panel has
   * nothing to say about it. Saying so beats printing ₺0,00 three times, which reads as a broken
   * request rather than a day that took no cash.</p>
   */
  protected readonly isEmpty = computed(() => {
    const money = this.money();

    return money.received.amount === 0 && money.paid.amount === 0 && money.onAccount === 0;
  });
}
