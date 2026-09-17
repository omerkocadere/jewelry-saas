import type { PureGoldRateQuoteDto, VaultHoldingDto, VaultSummaryDto } from '@core/api/models';
import { fineMetalUnit, type MetalUnit } from '@shared/money';

/** One holding, with the unit its has figure is written in. */
export interface HoldingRow extends VaultHoldingDto {
  readonly unit: MetalUnit;
}

/**
 * A has altın rate the card's cash was divided by, with the `DatePipe` format its read time is
 * printed in.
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

/** What a Kasa card prints. */
export interface VaultContentsView {
  readonly rows: readonly HoldingRow[];
  readonly totalPureGold: number;
  /** `null` for a drawer holding no silver — the card draws no silver line at all. */
  readonly totalPureSilver: number | null;
  /** False when a row has no has figure: the totals leave it out, and the card says so. */
  readonly isComplete: boolean;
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
  return {
    rows: vault.holdings.map((holding) => ({ ...holding, unit: fineMetalUnit(holding.fineMetal) })),
    totalPureGold: vault.totalPureGold,
    totalPureSilver: vault.totalPureSilver > 0 ? vault.totalPureSilver : null,
    isComplete: vault.isTotalComplete,
    rates: vault.rates.map((rate) => ({ ...rate, timeFormat: timeFormatOf(rate.asOf, now) })),
    isEmpty: vault.holdings.length === 0,
  };
}

function timeFormatOf(asOf: string | null, now: Date): RateLine['timeFormat'] {
  if (asOf === null) return null;

  return new Date(asOf).toDateString() === now.toDateString() ? 'HH:mm' : 'dd.MM HH:mm';
}
