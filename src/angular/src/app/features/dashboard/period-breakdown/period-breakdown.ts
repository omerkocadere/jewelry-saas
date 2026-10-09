import { formatNumber, formatPercent } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, signal } from '@angular/core';
import type {
  DisplayCurrency,
  PeriodBreakdownRowDto,
  SalesPeriodBreakdownDto,
} from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { currencySymbol, formatGrams, formatMoney } from '@shared/money';
import { EmptyState, UserName } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { ProgressBar } from 'primeng/progressbar';
import { TableModule } from 'primeng/table';
import { dimensionLabel, metricText } from '../dashboard-format';
import { rankBreakdown } from '../period-report';
import { PulsePeriod, Totals } from '../sales-calendar';
import { ShareDimension } from '../stock-shares';

/** Rows a list shows before "show all" — a phone's worth, and the ones a reader came for. */
const TOP_ROWS = 5;

/**
 * The two questions the lists answer, each with the dimensions that answer it, in reading order:
 * what sold and in which purity; who sold it and where.
 */
const GROUPS = [
  { key: 'what', dimensions: ['category', 'purity'] },
  { key: 'who', dimensions: ['seller', 'store'] },
] as const satisfies readonly { key: string; dimensions: readonly ShareDimension[] }[];

const DIMENSION_ROWS: Record<
  ShareDimension,
  (breakdown: SalesPeriodBreakdownDto) => PeriodBreakdownRowDto[]
> = {
  category: (b) => b.byCategory,
  purity: (b) => b.byPurity,
  seller: (b) => b.bySeller,
  store: (b) => b.byStore,
};

/** The metal a row is weighed in: whichever of the two weighs more, gold on a tie. */
function heavierMetal(totals: Totals): 'gold' | 'silver' {
  return totals.silver > totals.gold ? 'silver' : 'gold';
}

/** One row as it is printed. */
interface BreakdownItem {
  /** Stable across re-ranks, so a period switch moves a row instead of rebuilding it. */
  key: string;
  label: string;
  /** Only ever set on the seller list — a category cannot resign. */
  isDeleted: boolean;
  /** What the row sold for, with its symbol — the figure the list is ranked by. */
  revenue: string;
  /** Pieces sold, as a bare number — the column heading says what it counts. */
  pieces: string;
  /** Has in grams of the metal that weighs more in the row, bare; a dash where there is no weight. */
  fine: string;
  /** What the pieces weighed on the scale, bare — only the purity list prints it. */
  weight: string;
  /**
   * The same two in words — "13 adet · 412,30 gr", the weight dropped where there is none. Printed
   * under the name where the list is too narrow for a column apiece.
   */
  detail: string;
  /** 0–100, for the bar. */
  share: number;
  /** The share as the locale writes a percentage — "%48" in Turkish, "48%" in English. */
  shareText: string;
}

interface BreakdownList {
  dimension: ShareDimension;
  title: string;
  /**
   * Whether the list has a weight column. The purity list only: grams on the scale add up within one
   * purity, while a category, a seller or a store mixes 8 and 22 ayar and its honest sum is the has.
   */
  showsWeight: boolean;
  /** Every row that sold in the period, ranked. */
  items: BreakdownItem[];
  /** The rows on screen — all of them once expanded, else the first {@link TOP_ROWS}. */
  shown: BreakdownItem[];
  expanded: boolean;
}

/**
 * What the selected period's sales were made of, as two questions: **what sold** — by category and
 * by purity, a valuable out of the drawer as a row of its own beside the categories — and **who sold
 * it** — seller against seller, store against store.
 *
 * Directly under the table that says how the period is going. Every row carries all three readings
 * of itself: what it sold for, how many pieces, how much has — because "en çok satan" is heard as a
 * piece count, weighed in grams and paid for in lira, and a list that printed one of the three left
 * the reader to go and find the other two.
 *
 * **A table, one line a row.** A row used to be three lines — name and money, pieces and percentage,
 * then a bar — and a month of two sales took a screen. Each list is now a `p-table` in a card of its
 * own, with a column apiece for pieces, has, money and share (and weight, on the purity list); the
 * bar sits in the share column, beside its percentage. A list too narrow for a column apiece (a phone)
 * keeps the name, the money and the percentage, and the rest drops under the name — squeezed onto
 * one line there, "Omer Kocadere" was clipped to "Omer K".
 *
 * **Ranked by revenue, always.** The rows are in two metals and none — a gold bracelet, a silver
 * chain, a watch — and what they sold for is the one measure all of them share; ranked by has gold,
 * the watch that took the most money sat last with no share at all. No selector decides it, so the
 * same period never shows two orders.
 *
 * **Four short lists rather than one list behind a selector.** A report is read, not operated: a
 * jeweler who picked "Bugün" should see what sold, who sold it and where without a second tap, and
 * a day's trading is three categories and two sellers — there is room. Each list is cut to its top
 * {@link TOP_ROWS} so a month's worth does not push the next list off a phone.
 *
 * **Everything is arithmetic on data already in hand**: the response carries all three periods for
 * every row, so switching period issues no request.
 */
@Component({
  selector: 'app-period-breakdown',
  host: { class: 'block' },
  imports: [ButtonDirective, Card, EmptyState, ProgressBar, TableModule, UserName],
  templateUrl: './period-breakdown.html',
})
export class PeriodBreakdown {
  readonly breakdown = input.required<SalesPeriodBreakdownDto>();

  readonly period = input.required<PulsePeriod>();

  /** What the period is called on this page — "Bugün", or the day's own date. */
  readonly periodLabel = input.required<string>();

  /** The money the rows' revenue is in — the report's own answer, never re-derived. */
  readonly currency = input.required<DisplayCurrency>();

  private readonly lookup = inject(LookupData);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /**
   * Which lists are showing every row. Kept across a period switch on purpose: a reader who opened
   * the category list on "Bu ay" and taps "Bu hafta" is still reading the category list.
   */
  private readonly expanded = signal<ReadonlySet<ShareDimension>>(new Set());

  protected readonly groups = computed(() =>
    GROUPS.map((group) => ({
      key: group.key,
      heading: this.t(`reports.period.group.${group.key}`),
      lists: group.dimensions
        .map((dimension) => this.list(dimension))
        // A dimension with nothing sold in this period has no card: three "no sales" boxes in a row
        // say once what the table above already said.
        .filter((list) => list !== null),
    })).filter((group) => group.lists.length > 0),
  );

  private list(dimension: ShareDimension): BreakdownList | null {
    const rows = DIMENSION_ROWS[dimension](this.breakdown());

    if (!this.says(dimension, rows)) return null;

    const period = this.period();
    const expanded = this.expanded().has(dimension);
    const showsWeight = dimension === 'purity';

    const items = rankBreakdown(rows, period, 'revenue').map(
      ({ row, totals, share }): BreakdownItem => ({
        // The valuable is part of the identity: gram altın and a silver bar both arrive with no id
        // and no label, and are two rows.
        key: `${row.id ?? ''}:${row.valuable ?? ''}:${row.label}`,
        label: dimensionLabel(this.t, this.lookup, dimension, row),
        isDeleted: dimension === 'seller' && row.isDeleted,
        revenue: formatMoney(totals.revenue, this.locale, this.currency()),
        pieces: formatNumber(totals.count, this.locale, '1.0-0'),
        fine: this.fine(totals),
        weight: this.weight(row[period].weightGrams),
        detail: this.detail(totals, showsWeight ? row[period].weightGrams : 0),
        share,
        shareText: formatPercent(share / 100, this.locale, '1.0-0'),
      }),
    );

    if (items.length === 0) return null;

    return {
      dimension,
      // The period rides in the title, as it does on every period-scoped figure of the report: the
      // selector that set it is a screen above by the time these lists are read.
      title: this.t('reports.pulse.scopedTitle', {
        title: this.t(`reports.dimension.${dimension}`),
        period: this.periodLabel(),
      }),
      showsWeight,
      items,
      shown: expanded ? items : items.slice(0, TOP_ROWS),
      expanded,
    };
  }

  /**
   * Whether a dimension can say anything about this shop at all, whatever the period.
   *
   * A one-row list is a restatement of the total. The server already leaves the store list empty
   * when the page is narrowed to one store; a shop that *has* only one store, and one that sells
   * nothing with a purity, are the same case from the other side.
   */
  private says(dimension: ShareDimension, rows: readonly PeriodBreakdownRowDto[]): boolean {
    if (dimension === 'store') return this.lookup.stores().length > 1;
    if (dimension === 'purity') return rows.some((row) => row.id !== null && row.id !== undefined);

    return true;
  }

  /**
   * A row in pieces, and in has where it has any — both with their unit.
   *
   * A bare "786,01" under a heading that reads "sold" is taken for a piece count by every Turkish
   * reader, and the number that would actually answer that — 61 — is an order of magnitude away. A
   * fixed-price piece has no weight to show, so that half is dropped rather than zeroed.
   */
  private detail(totals: Totals, weightGrams: number): string {
    const text = (of: 'count' | 'gold' | 'silver') => metricText(this.t, this.locale, totals, of);
    const heavier = heavierMetal(totals);

    return [
      text('count'),
      weightGrams > 0 ? `${this.weight(weightGrams)} ${this.t('common.gramUnit')}` : null,
      totals[heavier] > 0 ? text(heavier) : null,
    ]
      .filter((part) => part !== null)
      .join(' · ');
  }

  /** The weight column's figure: grams on the scale, bare — a dash for pieces with none (a coin, a watch). */
  private weight(grams: number): string {
    return grams > 0 ? formatGrams(grams, this.locale) : '—';
  }

  /** The has column's figure: the heavier metal's grams, bare — a dash for a piece with no weight. */
  private fine(totals: Totals): string {
    const grams = totals[heavierMetal(totals)];

    return grams > 0 ? formatGrams(grams, this.locale) : '—';
  }

  /** "Ciro (₺)" — the unit rides the heading, so the cells stay bare numbers that line up. */
  protected readonly revenueHeading = computed(() =>
    this.t('reports.period.column.revenue', { currency: currencySymbol(this.currency()) }),
  );

  protected toggle(dimension: ShareDimension): void {
    this.expanded.update((open) => {
      const next = new Set(open);

      if (!next.delete(dimension)) next.add(dimension);

      return next;
    });
  }

  protected readonly topRows = TOP_ROWS;
}
