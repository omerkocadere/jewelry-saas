import { Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type {
  DisplayCurrency,
  GoodsFlowDto,
  GoodsKind,
  GoodsRowDto,
  GoodsSideDto,
  SettlementUnit,
} from '@core/api/models';
import { injectT, type TranslateFn } from '@core/i18n';
import { SessionStore } from '@core/state';
import { EarningPipe, FinePipe, fineUnitKey, isMetalUnit, SettlementPipe } from '@shared/money';
import { EmptyState, Explain } from '@shared/ui';
import { kindIcon, kindLabelKey, kindTone } from '@shared/valuables/valuable';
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
 * One goods row as the card draws it.
 *
 * <p><b>A piece says which register it is in</b>, because the server splits them: a gold ring, a
 * silver bracelet and a watch are three rows, and three rows all called "Ürün" would read as a
 * duplicate. The four substances need no such word — hurda, sarrafiye and gram altın are gold, a
 * silver bar is silver.</p>
 */
function toRow(row: GoodsRowDto, t: TranslateFn) {
  return {
    key: `${row.kind}:${row.fineUnit ?? 'none'}`,
    icon: goodsIcon(row.kind),
    tone: goodsTone(row.kind),
    // The counter's own word for the four substances rather than a second translation of them: the
    // same metal must not be "Hurda Altın" on the POS and something else here.
    label: t(row.kind === 'Product' ? 'daySummary.goodsProduct' : kindLabelKey(row.kind)),
    register:
      row.kind === 'Product' ? t(`daySummary.goodsRegister.${row.fineUnit ?? 'fixedCost'}`) : null,
    row,
  };
}

function toSide(key: string, label: string, side: GoodsSideDto, t: TranslateFn) {
  return { key, label, side, rows: side.rows.map((row) => toRow(row, t)) };
}

/**
 * ⭐ The goods half of a day: what was sold, what was bought, and how their has moved.
 *
 * <p><b>Has means one thing on this screen.</b> Every has here is the value the fişler were worked
 * out at — the figure their işlem kârı is the difference of — per register: has altın off gold
 * fişler, has gümüş off silver ones, none off a watch. The nominal fine metal a hallmark implies used
 * to sit here under the same word, a few lines above an "Altın kârı" computed from different
 * numbers.</p>
 *
 * <p><b>Has for the tenant, money for everyone.</b> A piece's has gives away its işçilik, so the server
 * sends it to admins only; a seller reads the counts and the lira, and no line on their card says a
 * figure was withheld.</p>
 *
 * <p><b>The lira is not a valuation of the goods.</b> It is <c>LineTotal</c> — the money two people
 * agreed on and exchanged — which is why it sits under the has in the muted weight rather than beside
 * it.</p>
 *
 * <p><b>Fark is not the profit.</b> It is the has of the goods bought less the has of the goods sold;
 * the profit also counts the has of the money that crossed, so the two figures differ on every day
 * money moved — its help says so.</p>
 *
 * <p>375 px: kind and line count left, the two figures stacked right. Nothing scrolls sideways and
 * nothing depends on a second column existing.</p>
 */
@Component({
  selector: 'app-goods-flow',
  imports: [Card, EarningPipe, EmptyState, Explain, FinePipe, RouterLink, SettlementPipe],
  templateUrl: './goods-flow.html',
})
export class GoodsFlow {
  private readonly session = inject(SessionStore);
  protected readonly t = injectT();

  /**
   * Whether this account can open the screen the heading's link points at.
   *
   * <p>Gün Sonu is drawn for every role and `/assets` is admin-only, so an ungated link would bounce a
   * seller to `/home`.</p>
   */
  protected readonly canOpenAssets = this.session.isTenantAdmin;

  /**
   * Whether the has lines are drawn at all — the server's own rule, mirrored so a seller's card does
   * not carry a column of "hesaplanmadı" for figures that were withheld rather than unknown.
   */
  protected readonly showsFine = this.session.canSeeEarnings;

  readonly goods = input.required<GoodsFlowDto>();

  /** The money every lira figure is read in — the server's own answer, never re-derived. */
  readonly currency = input.required<DisplayCurrency>();

  /**
   * The two directions, as one list the template walks twice.
   *
   * <p>Written as data rather than as the same markup pasted under two headings: the sold side and the
   * bought side are the same shape and must stay it.</p>
   */
  protected readonly sides = computed(() => {
    const goods = this.goods();

    return [
      toSide('sold', this.t('daySummary.goodsSold'), goods.sold, this.t),
      toSide('bought', this.t('daySummary.goodsBought'), goods.bought, this.t),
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

  /**
   * "Has altın hesaplanmadı" — a register with an unvalued line, named the way every has figure on the
   * card names its register. The server only ever totals has in a metal; anything else is named as it
   * came rather than turned into a key the catalog does not hold.
   */
  protected fineUnknown(unit: SettlementUnit): string {
    return this.t('daySummary.fineUnknown', {
      unit: isMetalUnit(unit) ? this.t(fineUnitKey(unit)) : unit,
    });
  }
}
