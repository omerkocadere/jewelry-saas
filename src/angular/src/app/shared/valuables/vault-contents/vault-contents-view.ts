import type { PureGoldRateQuoteDto, VaultHoldingDto, VaultSummaryDto } from '@core/api/models';
import { fineMetalUnit, type MetalUnit } from '@shared/money';

/** One holding, with the unit its has figure is written in. */
export interface HoldingRow extends VaultHoldingDto {
  readonly unit: MetalUnit;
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
  /** What the cash was divided by — printed, with its read time, by `RateLines`. */
  readonly rates: readonly PureGoldRateQuoteDto[];
}

/**
 * The server's drawer summary, shaped for the card.
 *
 * <p><b>Nothing is valued here.</b> Every has figure, both totals and whether they are complete come
 * from the server, where one rule values a drawer the way it values a fiş. This decides only how
 * each figure is written: which unit, and whether a silver line exists.</p>
 */
export function vaultContentsView(vault: VaultSummaryDto): VaultContentsView {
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
    rates: vault.rates,
  };
}
