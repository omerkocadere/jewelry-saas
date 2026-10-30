import { DatePipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import type { PureGoldRateQuoteDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SettlementPipe } from '@shared/money';

/**
 * A has altın rate some money was divided by, with the `DatePipe` format its read time is printed in.
 *
 * <p>`source` rides along from the server: a tenant that has set its own has fiyatı is measured by that
 * rather than by the market, and the line says so. It is the one figure here that can go stale while
 * looking current — a quote is as old as its stamp, a decision stays in force.</p>
 */
export interface RateLine extends PureGoldRateQuoteDto {
  /**
   * `HH:mm` for a quote read today, `dd.MM HH:mm` for an older one, `null` when the quote carries
   * no time at all.
   *
   * <p>The date is added rather than always printed because the everyday case is a quote a few
   * minutes old, and "14:32" is the whole of what a jeweler needs from it. A Friday quote still on
   * the screen on Monday is the case that must not read as today's.</p>
   */
  readonly timeFormat: 'HH:mm' | 'dd.MM HH:mm' | null;
}

/**
 * The server's rates, with how much of each read time to print.
 *
 * @param now The reader's current time — what "read today" is measured against.
 */
export function rateLinesOf(rates: readonly PureGoldRateQuoteDto[], now: Date): RateLine[] {
  return rates.map((rate) => ({ ...rate, timeFormat: timeFormatOf(rate.asOf, now) }));
}

function timeFormatOf(asOf: string | null, now: Date): RateLine['timeFormat'] {
  if (asOf === null) return null;

  return new Date(asOf).toDateString() === now.toDateString() ? 'HH:mm' : 'dd.MM HH:mm';
}

/**
 * What money on the screen was divided by to be read in has, and when that rate was read.
 *
 * <p>One line per currency, none when no money was valued: nothing else moves with the rate. Shared by
 * the Kasa page and Varlıklarım, both in the page header, so the same figure cannot be explained two
 * ways — and both mark the has figures this explains with the same `pi-sync`.</p>
 */
@Component({
  selector: 'app-rate-lines',
  imports: [DatePipe, SettlementPipe],
  templateUrl: './rate-lines.html',
  // No box of its own, so an empty list takes no slot in the caller's gap rhythm.
  host: { class: 'contents' },
})
export class RateLines {
  protected readonly t = injectT();

  readonly rates = input.required<readonly PureGoldRateQuoteDto[]>();

  // `new Date()` is read when the rates arrive, which is the moment "today" is asked about: a refresh
  // brings new rates and a new reading with it.
  protected readonly lines = computed(() => rateLinesOf(this.rates(), new Date()));
}
