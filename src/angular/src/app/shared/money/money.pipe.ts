import { inject, LOCALE_ID, Pipe, type PipeTransform } from '@angular/core';
import type { DisplayCurrency, SettlementUnit } from '@core/api/models';
import { injectT } from '@core/i18n';
import {
  formatEarning,
  formatFine,
  formatGrams,
  formatSettlement,
  isFiniteAmount,
  isMetalUnit,
} from './money';

/**
 * The template bindings over `money.ts`. Four, because they answer four different questions:
 * what a figure is worth, how many grams of metal there are (weighed or fine — both read at two
 * decimals), what a has is in words, and what a fiş earned.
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

    return formatSettlement(absolute ? Math.abs(value) : value, this.locale, unit);
  }
}

/**
 * Metal grams at the app-wide two decimals, with no unit after it:
 * `{{ product.gross | gram }}`, `{{ row.fineCostGrams | gram }}`. A has figure goes through here too
 * — it is stored at three decimals and printed at two.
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

/**
 * What something earned, in its own unit and signed: `{{ p.amount | earning: p.unit }}` →
 * `+0,05 has`, `+5,00 has gümüş`, `+100,00 €`.
 *
 * <p>The template face of {@link formatEarning}, which the list rows and tiles call directly — one
 * spelling of a profit whichever side of a binding it is built on. Pure: the language is fixed for
 * the tab, since switching it reloads the app.</p>
 */
@Pipe({ name: 'earning' })
export class EarningPipe implements PipeTransform {
  private readonly locale = inject(LOCALE_ID);
  private readonly t = injectT();

  transform(value: number | null | undefined, unit: SettlementUnit): string {
    return isFiniteAmount(value) ? formatEarning(value, unit, this.locale, this.t) : '';
  }
}

/**
 * A has figure with its metal: `{{ row.fine | fine: row.fineUnit }}` → `1,71 has`,
 * `45,00 has gümüş`.
 *
 * <p>The template face of {@link formatFine}. Empty for a missing figure and for a unit that is not a
 * metal, like every pipe here — the caller says what an unknown has reads as. Unsigned: a has figure
 * whose direction is the point is an earning, and {@link EarningPipe} is how that is written.</p>
 */
@Pipe({ name: 'fine' })
export class FinePipe implements PipeTransform {
  private readonly locale = inject(LOCALE_ID);
  private readonly t = injectT();

  transform(value: number | null | undefined, unit: SettlementUnit | null | undefined): string {
    if (!isFiniteAmount(value) || unit == null || !isMetalUnit(unit)) return '';

    return formatFine(value, unit, this.locale, this.t);
  }
}
