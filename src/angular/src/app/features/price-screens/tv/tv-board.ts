import { DatePipe } from '@angular/common';
import { Component, computed, input, LOCALE_ID, inject } from '@angular/core';
import type { PriceScreenDto, PriceScreenRowDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { mediaQuerySignal } from '@core/utils/media-query.signal';
import {
  boardFigures,
  currencySymbol,
  GROUP_ACCENT,
  groupRows,
  isFeedSilent,
  rowLabel,
  sinceFormat,
  type RowMove,
  type ScreenGroup,
} from '../price-screen-rows';
import { boardLayout } from './board-layout';

/**
 * The board a customer reads from the door: the shop, the time, and its buy and sell prices.
 *
 * <p><b>Sized to fit, not to scroll.</b> A TV cannot be scrolled, so the type scales with the lines the
 * fullest column holds and the room the prices really have — measured by the stylesheet off the price
 * area itself, not guessed from the window — so a board of eight rows reads as large as the screen
 * allows, a board of thirty still fits, and no size of window pushes one into the header or the footer.
 * Two columns across a landscape screen, the short sections together against the long one; one down a
 * portrait screen.</p>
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

  /** The sections in their columns, and the figures the stylesheet sizes the type by — see `boardLayout`. */
  protected readonly layout = computed(() => boardLayout(this.groups(), this.portrait()));

  /** The quote currency's symbol for the column headings — "₺" — so no figure needs one of its own. */
  protected readonly currencySymbol = computed(() =>
    currencySymbol(this.locale, this.board().quoteCurrency),
  );

  private readonly figures = boardFigures(this.locale);

  protected accent(group: ScreenGroup): string {
    return GROUP_ACCENT[group];
  }

  protected label(row: PriceScreenRowDto): string {
    return rowLabel(row, this.t);
  }

  protected price(row: PriceScreenRowDto, value: number | null): string | null {
    return this.figures(row, value);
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
