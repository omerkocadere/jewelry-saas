import { computed, inject, LOCALE_ID, type Signal } from '@angular/core';
import type { PriceScreenDto, PriceScreenRowDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { currencySymbol } from '@shared/money';
import {
  boardFigures,
  GROUP_ACCENT,
  groupRows,
  isFeedSilent,
  rowLabel,
  sinceFormat,
  type RowGroup,
  type ScreenGroup,
} from './price-screen-rows';

/** What a board shows about its prices, whichever screen draws it. */
export interface BoardView {
  readonly groups: Signal<RowGroup[]>;
  /** The line is cut, or the rate feed has gone quiet: no figure the market may have left behind. */
  readonly offline: Signal<boolean>;
  /** Live, no feed, or offline — in words, beside the dot that says the same in colour. */
  readonly status: Signal<string>;
  readonly updatedAt: Signal<Date | null>;
  /** "23:55" for earlier today, "Cuma 23:55" once the day has turned — a weekend's silence. */
  readonly since: Signal<'HH:mm' | 'EEEE HH:mm'>;
  /** The quote currency's symbol for the column headings — "₺" — so no figure needs one of its own. */
  readonly currencySymbol: Signal<string>;
  accent(group: ScreenGroup): string;
  label(row: PriceScreenRowDto): string;
  price(row: PriceScreenRowDto, value: number | null): string | null;
}

/**
 * The state a board derives from its line, once for both screens that draw one — a paired TV and the
 * app's `/live-prices` — so the two cannot disagree about when the figures come down or what the status
 * line says.
 *
 * <p>Built in an injection context: it reads the locale and the translations itself.</p>
 *
 * @param board The board on show, or `null` before the first one arrives.
 * @param stale Whether the line has gone quiet — `BoardLine.stale`.
 * @param clock The server's time now — `BoardLine.clock`.
 */
export function boardView(
  board: () => PriceScreenDto | null,
  stale: () => boolean,
  clock: () => Date,
): BoardView {
  const t = injectT();
  const locale = inject(LOCALE_ID);
  const figures = boardFigures(locale);

  // A board with no rows is not a silent feed, so no board yet reads the same as an empty one.
  const feedSilent = computed(() => isFeedSilent(board()?.rows ?? []));

  const updatedAt = computed(() => {
    const asOf = board()?.pricesAsOf;
    return asOf ? new Date(asOf) : null;
  });

  return {
    groups: computed(() => groupRows(board()?.rows ?? [])),
    offline: computed(() => stale() || feedSilent()),
    status: computed(() => {
      if (stale()) return t('priceScreen.offline');
      return feedSilent() ? t('priceScreen.noFeed') : t('priceScreen.live');
    }),
    updatedAt,
    since: computed(() => {
      const at = updatedAt();
      return at ? sinceFormat(at, clock()) : 'HH:mm';
    }),
    currencySymbol: computed(() => {
      const current = board();
      return current ? currencySymbol(current.quoteCurrency) : '';
    }),
    accent: (group) => GROUP_ACCENT[group],
    label: (row) => rowLabel(row, t),
    price: (row, value) => figures(row, value),
  };
}
