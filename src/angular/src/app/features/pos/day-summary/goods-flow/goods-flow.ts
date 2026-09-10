import { Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { DisplayCurrency, GoodsFlowDto, GoodsKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { FineGramPipe, SettlementPipe } from '@shared/money';
import { EmptyState, Explain } from '@shared/ui';
import { kindIcon, kindTone } from '@shared/valuables/valuable';
import { effectiveHasRate } from './goods-rate';
import { Card } from 'primeng/card';

/**
 * What a barcoded piece shows instead of a metal's own glyph — it is stock, not a substance.
 *
 * <p>Routed through {@link kindIcon} for everything else rather than given its own map: the same
 * drawer of hurda has to read the same on the POS basket, the drawer list and here, and a second
 * table would be free to drift from the first.</p>
 */
function goodsIcon(kind: GoodsKind): string {
  return kind === 'Product' ? 'pi-tag' : kindIcon(kind);
}

function goodsTone(kind: GoodsKind): string {
  return kind === 'Product' ? 'text-primary' : kindTone(kind);
}

/**
 * What the counter calls this kind.
 *
 * <p>Reuses `sale.tenderKind.*` for the five substances rather than translating them a second time.
 * The same metal must not be "Hurda Altın" on the POS and something else on the day summary, and two
 * key sets is how that happens the first time somebody rewords one of them.</p>
 */
function goodsLabelKey(kind: GoodsKind): string {
  return kind === 'Product' ? 'daySummary.goodsProduct' : `sale.tenderKind.${kind}`;
}

/**
 * ⭐ The metal half of a day: what was sold, what was bought, and how the position moved.
 *
 * <p><b>Two figures per row, and the has one is the answer.</b> The grams are what the shop holds
 * and they never change again; the lira is <c>LineTotal</c> — the money two people agreed on and
 * actually exchanged, which says nothing about what the goods are worth now. A jeweler reads the
 * first, which is why the money sits under it in the muted weight rather than beside it.</p>
 *
 * <p><b>The lira is not a valuation of the gold, and calling it one was the bug in the help text.</b>
 * "The money is only that morning's price for it" framed the column as a conversion — it is the
 * negotiated total, and nothing about a fiş is fixed in the morning: the rate is sealed at the
 * moment it is rung up.</p>
 *
 * <p><b>The period's own sealed rate heads the card, because the two figures below it are prices and
 * a price needs something to be a price relative to.</b> It is not today's quote: over a month that
 * would price August's trading in September and open a gap that reads as good or bad buying which
 * never happened. Each fiş already carries the rate it was rung up at — <c>SealedHasRate</c> weighs
 * them by the metal each moved.</p>
 *
 * <p><b>The two sides are compared to that rate, never to each other.</b> The sold side sits above it
 * on every product sale, loss-making ones included, because a piece's price contains labour; the
 * bought side sits below it on every hurda, because the shop pays a buying milyem. Subtracting one
 * from the other reads a margin off two figures that measure different things — the mistake the help
 * text now names outright.</p>
 *
 * <p><b>Each side also states what a gram of has changed hands for</b> — see {@link effectiveHasRate}.
 * Both halves of that division were already on the card and nobody was doing it, which left the
 * shop's central pair of numbers ("hası kaça aldım, kaça verdim") to be worked out by eye or, worse,
 * by netting the two sides against each other.</p>
 *
 * <p><b>Silver prints no has, because it holds none.</b> Zero would read as a counter worth nothing
 * rather than as metal this column does not measure, so the line is simply absent and the money
 * stands alone.</p>
 *
 * <p>375 px: kind and line count left, the two figures stacked right. Nothing scrolls sideways and
 * nothing depends on a second column existing.</p>
 */
@Component({
  selector: 'app-goods-flow',
  imports: [EmptyState, Explain, FineGramPipe, RouterLink, SettlementPipe, Card],
  templateUrl: './goods-flow.html',
})
export class GoodsFlow {
  protected readonly t = injectT();

  /**
   * Whether this account can open the screen the heading's link points at.
   *
   * <p>Gün Sonu is drawn for every role and `/assets` is admin-only, so an ungated link would bounce a
   * seller to `/home`. Read from the session rather than passed in: it is this component's own link,
   * and a parent forwarding it would be a second place to forget.</p>
   */
  protected readonly isAdmin = inject(SessionStore).isTenantAdmin;

  protected readonly icon = goodsIcon;
  protected readonly tone = goodsTone;
  protected readonly labelKey = goodsLabelKey;

  readonly goods = input.required<GoodsFlowDto>();

  /** The money every lira figure is read in — the server's own answer, never re-derived. */
  readonly currency = input.required<DisplayCurrency>();

  /**
   * The two directions, as one list the template walks twice.
   *
   * <p>Written as data rather than as the same twenty lines of markup pasted under two headings: the
   * sold side and the bought side are the same shape and must stay it, and a second copy is where
   * one of them quietly stops printing its has figure.</p>
   */
  protected readonly sides = computed(() => {
    const goods = this.goods();

    return [
      {
        key: 'sold',
        label: this.t('daySummary.goodsSold'),
        side: goods.sold,
        rate: effectiveHasRate(goods.sold),
      },
      {
        key: 'bought',
        label: this.t('daySummary.goodsBought'),
        side: goods.bought,
        rate: effectiveHasRate(goods.bought),
      },
    ];
  });

  /**
   * Whether anything crossed the counter as goods.
   *
   * <p>An all-cash day of services or a day of pure collection is real and has nothing to show here.
   * Saying so beats three rows of noughts, which read as a request that failed.</p>
   */
  protected readonly isEmpty = computed(() => {
    const goods = this.goods();

    return goods.sold.rows.length === 0 && goods.bought.rows.length === 0;
  });
}
