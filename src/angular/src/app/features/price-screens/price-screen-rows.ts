import type { PriceScreenLineKind, PriceScreenRowDto } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { turkeyDay } from './tv/turkey-time';

/** A board's sections, top to bottom: gold by the gram, coins by the piece, silver, notes. */
export type ScreenGroup = 'gold' | 'coins' | 'silver' | 'currency';

/** A section and what is under it — a TV's priced rows, or the admin's checklist of what it may show. */
export interface RowGroup<T extends Pick<PriceScreenRowDto, 'kind'> = PriceScreenRowDto> {
  readonly group: ScreenGroup;
  readonly rows: readonly T[];
}

const GROUP_OF: Record<PriceScreenLineKind, ScreenGroup> = {
  PureGold: 'gold',
  GoldBar: 'gold',
  ScrapGold: 'gold',
  GoldCoin: 'coins',
  SilverBar: 'silver',
  Cash: 'currency',
};

const GROUP_ORDER: readonly ScreenGroup[] = ['gold', 'coins', 'silver', 'currency'];

/** Each section's heading in the metal's own colour — the product's tender vocabulary, not a new one. */
export const GROUP_ACCENT: Readonly<Record<ScreenGroup, string>> = {
  gold: 'text-tender-gold',
  coins: 'text-tender-gold',
  silver: 'text-tender-silver',
  currency: 'text-tender-cash',
};

/**
 * The rows under their sections, in the order the server sent them — the catalog's, which is a
 * board's. A section with nothing to show is left out rather than drawn as an empty heading.
 */
export function groupRows<T extends Pick<PriceScreenRowDto, 'kind'>>(
  rows: readonly T[],
): RowGroup<T>[] {
  return GROUP_ORDER.map((group) => ({
    group,
    rows: rows.filter((row) => GROUP_OF[row.kind] === group),
  })).filter((section) => section.rows.length > 0);
}

/**
 * How long a screen may hear nothing before it stops trusting its figures. The server sends a board
 * whenever one changes and a ping every 30 s otherwise, so two missed pings mean the line is cut —
 * and a price that stays up after the market has moved is one the shop may be held to.
 */
export const STALE_AFTER_MS = 60_000;

export function isStale(
  lastMessageAt: number | null,
  now: number,
  limitMs = STALE_AFTER_MS,
): boolean {
  return lastMessageAt === null || now - lastMessageAt > limitMs;
}

/**
 * Whether the rate feed has gone quiet: every row unquoted on both sides. One live figure anywhere
 * means it is still talking, and a board with no rows is the owner's choice, not an outage.
 */
export function isFeedSilent(rows: readonly Pick<PriceScreenRowDto, 'buy' | 'sell'>[]): boolean {
  return rows.length > 0 && rows.every((row) => row.buy === null && row.sell === null);
}

/** "Since 23:55" the same shop day; "since Friday 23:55" once the day has turned — counted in Turkey. */
export function sinceFormat(at: Date, now: Date): 'HH:mm' | 'EEEE HH:mm' {
  return turkeyDay(at) === turkeyDay(now) ? 'HH:mm' : 'EEEE HH:mm';
}

export type Move = -1 | 0 | 1;

export interface RowMove {
  readonly buy: Move;
  readonly sell: Move;
}

function move(before: number | null | undefined, after: number | null): Move {
  if (before === null || before === undefined || after === null || before === after) return 0;
  return after > before ? 1 : -1;
}

/**
 * Which way each price went since the previous board, by asset. Nothing moved on the first board, and
 * a side that was or became unquoted did not move either — it appeared or went dark, which the screen
 * shows another way.
 */
export function priceMoves(
  previous: readonly PriceScreenRowDto[] | null,
  next: readonly PriceScreenRowDto[],
): Map<string, RowMove> {
  const before = new Map((previous ?? []).map((row) => [row.assetKey, row]));

  return new Map(
    next.map((row) => {
      const was = before.get(row.assetKey);
      return [row.assetKey, { buy: move(was?.buy, row.buy), sell: move(was?.sell, row.sell) }];
    }),
  );
}

/** "22K" → "22"; a silver mark ("999") has no karat to strip. */
export function karatNumber(purity: string): string {
  return purity.endsWith('K') ? purity.slice(0, -1) : purity;
}

/**
 * What a row is called on a screen. A coin by its catalog code — the TV has no session to look the
 * catalog up with — a note by its currency, has, gold and silver by what a jeweler's board says.
 */
export function rowLabel(
  row: Pick<PriceScreenRowDto, 'kind' | 'purity' | 'currency' | 'coinCode'>,
  t: TranslateFn,
): string {
  switch (row.kind) {
    case 'PureGold':
      return t('priceScreen.row.pureGold');
    case 'GoldCoin':
      return t(`goldCoin.${row.coinCode}`);
    case 'Cash':
      return t(`settlementUnit.${row.currency}`);
    case 'GoldBar':
      // The 24-karat gram bar is the board's headline item, and every board calls it by one name.
      return row.purity === '24K'
        ? t('priceScreen.row.gramGold')
        : t('priceScreen.row.goldBar', { karat: karatNumber(row.purity ?? '') });
    case 'ScrapGold':
      return t('priceScreen.row.scrapGold', { karat: karatNumber(row.purity ?? '') });
    case 'SilverBar':
      return t('priceScreen.row.silver');
  }
}

/**
 * How a board writes a figure: two places for gold, silver and coins, up to four for a note — a kur is
 * quoted finer than a gram, as the counter rounds it. An unquoted side is `null`, never a zero.
 */
export function boardFigures(
  locale: string,
): (row: Pick<PriceScreenRowDto, 'kind'>, value: number | null) => string | null {
  const metal = new Intl.NumberFormat(locale, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  });
  const note = new Intl.NumberFormat(locale, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 4,
  });

  return (row, value) =>
    value === null ? null : (row.kind === 'Cash' ? note : metal).format(value);
}

/** The quote currency's symbol for a board's column headings — "₺" — so no figure needs one of its own. */
export function currencySymbol(locale: string, currency: string): string {
  return (
    new Intl.NumberFormat(locale, { style: 'currency', currency })
      .formatToParts(0)
      .find((part) => part.type === 'currency')?.value ?? ''
  );
}
