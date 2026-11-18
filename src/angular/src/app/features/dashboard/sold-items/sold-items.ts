import { formatDate, formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { GetSoldItemsParams, SoldItemDto } from '@core/api/models';
import { ReportsService } from '@core/api/reports/reports.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { TableState, TableStateDirective } from '@core/ui';
import { formatGrams, formatMoney } from '@shared/money';
import { CardHeader, EmptyState, LoadError, UserName } from '@shared/ui';
import { KARAT_OPTIONS } from '@shared/utils/product-helpers';
import { kindIcon, kindLabelKey, kindTone } from '@shared/valuables/valuable';
import { Card } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { categoryLabel, valuableLabel } from '../dashboard-format';
import { purityLabel } from '../purity-label';
import { PulsePeriod } from '../sales-calendar';

/** The order the list opens in: the sale just made is the first row. */
const NEWEST_FIRST = 'soldAt desc';

/** One sale as it is printed. */
interface SoldRow {
  id: number;
  /** What was sold: the piece's own name, its category where nobody named it, or the valuable. */
  name: string;
  /** "× 2" beside a line that sold more than one piece — two çeyrek rung up together. */
  pieces: string;
  /** The piece's barcode, or the fiş the valuable went out on. */
  reference: string;
  icon: string;
  tone: string;
  /** The category of a shelf piece; "Sarrafiye" for a coin; empty where the name already says it. */
  category: string;
  /** "22 Ayar" — empty for a piece with no purity, a watch. */
  purity: string;
  /** "12,40 gr" — empty for a coin, which is counted, and for a piece nobody weighed. */
  weight: string;
  seller: string;
  sellerDeleted: boolean;
  store: string;
  /** The hour for a day's list; the day and the hour once the list spans more than one. */
  soldAt: string;
  /** What the line came to, in the money its fiş was written in. */
  price: string;
  /** The public page of the piece, where it has one. */
  link: string[] | null;
}

/**
 * Everything sold in the selected period, line by line, newest first.
 *
 * The lists above this say what sold by category and who sold it; this is the answer to the question
 * they raise — "hangisi?". A jeweler reading "Bilezik, 3 adet" wants the three bracelets, and one
 * reading "Çeyrek, 2 adet" wants to see the fiş they went out on.
 *
 * **The same sales the figures above count** — a sale is a goods line on a completed fiş, and both
 * read exactly those lines. A line is a row here whatever it holds: two çeyrek rung up together are
 * one row marked "× 2", which is why the count under the title is the pieces the figures count and
 * not the rows of this table.
 *
 * **A table, on the app's own `TableState`** — paged and sorted by the server like every other list.
 * The period and the store are read inside `params`, not held as filters: they are the question the
 * page is asking, so a change asks at once and returns the list to its first page by itself.
 *
 * **One table at every width.** On a phone the columns a row cannot fit are folded into a line under
 * the name, which leaves two columns — what sold and what it sold for — and nothing to scroll
 * sideways. From `lg` each of them is a column of its own, and most of them sort.
 *
 * Read live, where the report is cached: a sale made a minute ago is here at once.
 */
@Component({
  selector: 'app-sold-items',
  host: { class: 'block' },
  imports: [
    Card,
    CardHeader,
    EmptyState,
    LoadError,
    RouterLink,
    TableModule,
    TableStateDirective,
    UserName,
  ],
  providers: [TableState],
  templateUrl: './sold-items.html',
})
export class SoldItems {
  /**
   * First day of the period, as the server cut it (`SalesReportDto.periodStarts`) — never a date
   * computed here: the figures above were counted from it, and a list that opened a day earlier
   * would hold a sale the count beside its own title does not.
   */
  readonly from = input.required<string>();

  /**
   * Last day of the period — the day the page is reading, by the same rule. Today when it is read
   * live; and when it is read as of a day that has ended, what keeps a sale made since out of a
   * list headed with that day's date.
   */
  readonly to = input.required<string>();

  /** The store the page is narrowed to, or `undefined` for the whole tenant. */
  readonly storeId = input.required<number | undefined>();

  readonly period = input.required<PulsePeriod>();

  /** What the period is called on this page — "Bugün", or the day's own date. */
  readonly periodLabel = input.required<string>();

  /** How many pieces the figures above this table count for the period — printed under its title. */
  readonly soldCount = input.required<number>();

  private readonly reports = inject(ReportsService);
  private readonly lookup = inject(LookupData);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  protected readonly table = inject(TableState<SoldItemDto>);

  constructor() {
    this.table.connectSource({
      params: (_, page): GetSoldItemsParams => ({
        ...page,
        // A header the reader tapped wins; until one is, the newest sale leads.
        OrderBy: page.OrderBy ?? NEWEST_FIRST,
        // UTC calendar dates, both ends inclusive — the days the report's own periods are cut on.
        From: this.from(),
        To: this.to(),
        StoreId: this.storeId(),
      }),
      // Suppressed: the card draws its own failure, with a retry.
      fetch: (params) => this.reports.getSoldItems(params, suppressErrors()),
    });
  }

  /** Whether the list is asking — the page's refresh button waits on it with its own requests. */
  readonly loading = computed(() => this.table.status() === 'loading');

  /**
   * Asks again, from the header's refresh — for the page the reader is on. The table stays on
   * screen through a refresh, and being sent back to its first page to see the same rows again
   * helps nobody.
   */
  reload(): void {
    this.table.refresh();
  }

  /**
   * A store column only where it can differ from row to row: a tenant with one store, and a page
   * narrowed to one, would print the same name on every line.
   */
  protected readonly showStore = computed(
    () => this.storeId() === undefined && this.lookup.stores().length > 1,
  );

  /** Columns the table has, for the empty row to span. */
  protected readonly columnCount = computed(() => (this.showStore() ? 8 : 7));

  protected readonly title = computed(() =>
    this.t('reports.pulse.scopedTitle', {
      title: this.t('reports.period.soldItems.title'),
      period: this.periodLabel(),
    }),
  );

  /** "6 adet" under the title — the pieces the figures above count, which these rows add up to. */
  protected readonly countLabel = computed(() =>
    this.t('reports.period.soldItems.count', {
      count: formatNumber(this.soldCount(), this.locale, '1.0-0'),
    }),
  );

  protected readonly rows = computed<SoldRow[]>(() => {
    // A day's list is read by the hour. Past a day, the hour alone says nothing about which day.
    const stamp = this.period() === 'day' ? 'HH:mm' : 'd MMM HH:mm';

    return this.table.items().map((item) => {
      const valuable = item.valuable ?? null;
      const category = categoryLabel(this.lookup, item.categoryId, item.categoryCode ?? '');

      return {
        id: item.id,
        name: valuable
          ? valuableLabel(this.t, valuable, item.coinCode)
          : item.productName?.trim() || category,
        pieces: item.pieces > 1 ? `× ${formatNumber(item.pieces, this.locale, '1.0-0')}` : '',
        // A valuable has no barcode; the fiş it went out on is what finds it again.
        reference: item.productCode ?? item.documentNo,
        icon: valuable ? kindIcon(valuable) : 'pi-tag',
        tone: valuable ? kindTone(valuable) : 'text-muted-color',
        // A coin is named by its own name, so its kind is worth a column; a bar's name is its kind.
        category:
          valuable === 'GoldCoin' ? this.t(kindLabelKey(valuable)) : valuable ? '' : category,
        purity: this.purity(item),
        weight:
          item.weight != null
            ? `${formatGrams(item.weight, this.locale)} ${this.t('common.gramUnit')}`
            : '',
        seller: item.sellerName,
        sellerDeleted: item.sellerIsDeleted,
        store: item.storeName,
        // The reader's own clock: unlike the day buckets above, an hour is only an hour somewhere.
        soldAt: formatDate(item.soldAt, stamp, this.locale),
        price: formatMoney(item.lineTotal, this.locale, item.currency),
        link: item.shortCode ? ['/product', item.shortCode] : null,
      };
    });
  });

  /**
   * "22 Ayar" or "925", from the piece's own karat. Its number and its metal are both read off the
   * one table that knows them (`KARAT_OPTIONS`) rather than parsed out of the wire name: a line
   * here carries the karat itself, which says which metal it is more surely than any threshold.
   */
  private purity(item: SoldItemDto): string {
    const karat = KARAT_OPTIONS.find((option) => option.value === item.purity);

    return karat
      ? purityLabel(this.t, karat.numericValue, karat.metalType === 'Gold' ? 'gold' : 'silver')
      : '';
  }
}
