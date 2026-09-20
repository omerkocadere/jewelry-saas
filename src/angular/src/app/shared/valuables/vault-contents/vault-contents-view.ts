import type { PureGoldRateQuoteDto, VaultHoldingDto, VaultSummaryDto } from '@core/api/models';
import { fineMetalUnit, type MetalUnit } from '@shared/money';

/** One holding, with the unit its has figure is written in. */
export interface HoldingRow extends VaultHoldingDto {
  readonly unit: MetalUnit;
}

/**
 * A has altın rate the card's cash was divided by, with the `DatePipe` format its read time is
 * printed in.
 *
 * <p>`source` rides along from the server: a shop that has set its own has fiyatı is measured by that
 * rather than by the market, and the card says so. It is the one figure here that can go stale while
 * looking current — a quote is as old as its stamp, a decision stays in force.</p>
 */
export interface RateLine extends PureGoldRateQuoteDto {
  /**
   * `HH:mm` for a quote read today, `dd.MM HH:mm` for an older one, `null` when the quote carries
   * no time at all.
   *
   * <p>The date is added rather than always printed because the everyday case is a quote a few
   * minutes old, and "14:32" is the whole of what a jeweler needs from it. A Friday quote still on
   * the card on Monday is the case that must not read as today's.</p>
   */
  readonly timeFormat: 'HH:mm' | 'dd.MM HH:mm' | null;
}

/** The heading of a total the card prints, and the key it is labelled by. */
export type TotalLabelKey = 'vault.totalPureGold' | 'vault.totalPureSilver';

/** What a Kasa card prints. */
export interface VaultContentsView {
  readonly rows: readonly HoldingRow[];
  readonly totalPureGold: number;
  /** `null` for a drawer holding no silver at all — the card draws no silver line. */
  readonly totalPureSilver: number | null;
  /**
   * The totals a row with no has figure was left out of, by their own headings — so the card warns
   * over the figure that is short and says nothing over the one that is whole.
   *
   * <p>Per register because the two are unrelated: an unvalued sterling note shortens the drawer's
   * gold and leaves its silver bars exactly right, and one warning for both was wrong about one of
   * them every time.</p>
   */
  readonly shortTotals: readonly TotalLabelKey[];
  readonly rates: readonly RateLine[];
  readonly isEmpty: boolean;
}

/**
 * The server's drawer summary, shaped for the card.
 *
 * <p><b>Nothing is valued here.</b> Every has figure, both totals and whether they are complete come
 * from the server, where one rule values a drawer the way it values a fiş. This decides only how
 * each figure is written: which unit, whether a silver line exists, and how much of a rate's read
 * time to print.</p>
 *
 * @param now The reader's current time — what "read today" is measured against.
 */
export function vaultContentsView(vault: VaultSummaryDto, now: Date): VaultContentsView {
  const rows = vault.holdings.map((holding) => ({
    ...holding,
    unit: fineMetalUnit(holding.fineMetal),
  }));

  // A drawer that holds silver gets the silver line whatever it came to — including zero, which is
  // what an unvalued bar leaves behind. Hiding the figure and warning that it is short would point at
  // nothing.
  const holdsSilver = rows.some((row) => row.fineMetal === 'Silver');

  return {
    rows,
    totalPureGold: vault.totalPureGold,
    totalPureSilver: holdsSilver ? vault.totalPureSilver : null,
    shortTotals: [
      ...(vault.isTotalPureGoldComplete ? [] : (['vault.totalPureGold'] as const)),
      ...(holdsSilver && !vault.isTotalPureSilverComplete
        ? (['vault.totalPureSilver'] as const)
        : []),
    ],
    rates: vault.rates.map((rate) => ({ ...rate, timeFormat: timeFormatOf(rate.asOf, now) })),
    isEmpty: vault.holdings.length === 0,
  };
}

function timeFormatOf(asOf: string | null, now: Date): RateLine['timeFormat'] {
  if (asOf === null) return null;

  return new Date(asOf).toDateString() === now.toDateString() ? 'HH:mm' : 'dd.MM HH:mm';
}
