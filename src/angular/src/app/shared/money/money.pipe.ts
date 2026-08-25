import { inject, LOCALE_ID, Pipe, type PipeTransform } from '@angular/core';
import type { DisplayCurrency, SettlementUnit } from '@core/api/models';
import { formatGrams, formatMoney, isFiniteAmount, isMetalUnit } from './money';

/**
 * The template bindings over `money.ts`. Two, because they answer two different questions.
 *
 * <p>There were three: an `appCurrency` that took a {@link DisplayCurrency} and produced, byte for
 * byte, what {@link SettlementPipe} produces for the same figure. Two names for one output is a
 * choice every call site has to make and no call site can make wrongly — which is the tell. It is
 * gone, and its nineteen bindings now say `settlement`.</p>
 */

/**
 * An amount in the unit it is actually denominated in.
 *
 * <p>A current-account balance is not money or metal — it is whichever the row says, and a component
 * that guessed would print "20,00 ₺" over a twenty-gram gold debt. That is the single most expensive
 * mistake these screens can make, so the unit travels with the number everywhere and this is the one
 * place that reads it. Branching here is also what keeps a metal unit away from `Intl`, which throws
 * on one — see {@link formatMoney}.</p>
 *
 * ```html
 * {{ balance.balance | settlement: balance.unit }}     <!-- 12.450,00 ₺  ·  20,00 gr -->
 * {{ line.debit | settlement: unit : true }}           <!-- unsigned, for a borç/alacak column -->
 * {{ product.price | settlement: product.currencyCode }}
 * ```
 */
@Pipe({ name: 'settlement' })
export class SettlementPipe implements PipeTransform {
  // `LOCALE_ID`, not `LanguageManager`: app.config provides the token *from* that signal, so they
  // are the same string, and this is the token the rest of the app already reads.
  private readonly locale = inject(LOCALE_ID);

  /**
   * @param unit The unit the figure is in. Optional, defaulting to lira, because the DTOs that carry
   *   a price declare it nullable — `appCurrency`, whose bindings these now are, took it that way
   *   and a required parameter would have turned five of them into template type errors over a
   *   value the backend genuinely may not send.
   * @param absolute Drop the sign — for a column whose heading already says the direction.
   */
  transform(
    value: number | null | undefined,
    unit?: SettlementUnit | DisplayCurrency | null,
    absolute = false,
  ): string {
    if (!isFiniteAmount(value)) return '';

    const amount = absolute ? Math.abs(value) : value;
    const denomination = unit ?? 'TRY';

    return isMetalUnit(denomination)
      ? `${formatGrams(amount, this.locale)} gr`
      : formatMoney(amount, this.locale, denomination);
  }
}

/**
 * A metal weight at the app-wide two decimals, with no unit after it:
 * `{{ product.gross | gram }}`.
 *
 * Distinct from `settlement: 'PureGoldGram'`, which appends "gr" — these callers sit under a column
 * heading that already says the unit, and repeating it in every cell is noise. That difference in
 * output is the whole reason there are two pipes rather than one with a flag.
 */
@Pipe({ name: 'gram' })
export class GramPipe implements PipeTransform {
  private readonly locale = inject(LOCALE_ID);

  transform(value: number | null | undefined): string {
    return isFiniteAmount(value) ? formatGrams(value, this.locale) : '';
  }
}
