import { DatePipe } from '@angular/common';
import { Component, computed, input, LOCALE_ID, inject } from '@angular/core';
import type { PriceScreenDto, PriceScreenRowDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { mediaQuerySignal } from '@core/utils/media-query.signal';
import {
  groupRows,
  isFeedSilent,
  rowLabel,
  sinceFormat,
  type RowMove,
  type ScreenGroup,
} from '../price-screen-rows';

/** Each section's heading in the metal's own colour — the product's tender vocabulary, not a new one. */
const ACCENT: Record<ScreenGroup, string> = {
  gold: 'text-tender-gold',
  coins: 'text-tender-gold',
  silver: 'text-tender-silver',
  currency: 'text-tender-cash',
};

/**
 * The board a customer reads from the door: the shop, the time, and its buy and sell prices.
 *
 * <p><b>Sized to fit, not to scroll.</b> A TV cannot be scrolled, so the type scales with the number of
 * lines it has to hold — two columns across a landscape screen, one down a portrait one — and a board of
 * eight rows reads as large as the screen allows while a board of thirty still fits.</p>
 *
 * <p><b>No figure when the line is cut.</b> A stale board — the TV hearing nothing, or the rate feed
 * gone quiet so that no row has a price — shows the one sentence a customer needs, ask for today's
 * price, and since when; never a number the market has since left.</p>
 */
@Component({
  selector: 'app-tv-board',
  imports: [DatePipe],
  templateUrl: './tv-board.html',
  styleUrl: './tv-board.css',
})
export class TvBoard {
  readonly board = input.required<PriceScreenDto>();
  readonly stale = input.required<boolean>();
  readonly moves = input.required<ReadonlyMap<string, RowMove>>();
  readonly clock = input.required<Date>();

  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);

  private readonly portrait = mediaQuerySignal('(orientation: portrait)');

  protected readonly groups = computed(() => groupRows(this.board().rows));

  /** The rate feed has gone quiet: the TV is connected, but no row has a price. */
  protected readonly feedSilent = computed(() => isFeedSilent(this.board().rows));

  /** Either way the figures cannot be stood behind, and the board says to ask. */
  protected readonly offline = computed(() => this.stale() || this.feedSilent());

  /**
   * The most lines one column has to hold — a heading and its rows per section — which the stylesheet
   * divides the screen's height by. Sections never split across columns, so the fullest column decides.
   */
  protected readonly lines = computed(() => {
    const heights = this.groups().map((section) => section.rows.length + 1);
    const total = heights.reduce((sum, height) => sum + height, 0);
    if (this.portrait() || heights.length < 2) return Math.max(total, 6);

    // Two columns, sections kept whole: the best split's taller side.
    let best = total;
    for (let cut = 1; cut < heights.length; cut++) {
      const left = heights.slice(0, cut).reduce((sum, height) => sum + height, 0);
      best = Math.min(best, Math.max(left, total - left));
    }
    return Math.max(best, 6);
  });

  /** The quote currency's symbol for the column headings — "₺" — so no figure needs one of its own. */
  protected readonly currencySymbol = computed(
    () =>
      new Intl.NumberFormat(this.locale, {
        style: 'currency',
        currency: this.board().quoteCurrency,
      })
        .formatToParts(0)
        .find((part) => part.type === 'currency')?.value ?? '',
  );

  private readonly metal = computed(
    () =>
      new Intl.NumberFormat(this.locale, { minimumFractionDigits: 2, maximumFractionDigits: 2 }),
  );

  // A kur is quoted finer than a gram: four places at most, as the counter rounds it.
  private readonly note = computed(
    () =>
      new Intl.NumberFormat(this.locale, { minimumFractionDigits: 2, maximumFractionDigits: 4 }),
  );

  protected accent(group: ScreenGroup): string {
    return ACCENT[group];
  }

  protected label(row: PriceScreenRowDto): string {
    return rowLabel(row, this.t);
  }

  protected price(row: PriceScreenRowDto, value: number | null): string | null {
    if (value === null) return null;
    return (row.kind === 'Cash' ? this.note() : this.metal()).format(value);
  }

  protected readonly updatedAt = computed(() => {
    const asOf = this.board().pricesAsOf;
    return asOf ? new Date(asOf) : null;
  });

  /** "23:55" for earlier today, "Cuma 23:55" once the day has turned — a weekend's silence. */
  protected readonly since = computed(() => {
    const at = this.updatedAt();
    return at ? sinceFormat(at, this.clock()) : 'HH:mm';
  });
}
