import { inject, LOCALE_ID, Pipe, type PipeTransform } from '@angular/core';
import type { DisplayCurrency, SettlementUnit } from '@core/api/models';
import { injectT } from '@core/i18n';
import {
  formatEarning,
  formatFine,
  formatFineGrams,
  formatGrams,
  formatSettlement,
  isFiniteAmount,
  isMetalUnit,
} from './money';

/**
 * The template bindings over `money.ts`. Five, because they answer five different questions:
 * what a figure is worth, what a scale read, how much fine metal a calculation produced, what that
 * has is in words, and what a fiş earned.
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

/**
 * Fine metal at three decimals, with an optional sign: `{{ row.profit | fineGram: true }}` → `+0,344`.
 *
 * <p><b>Three, not the two `gram` prints.</b> A weighed gram is what the scale reads and a jeweler's
 * scale reads two; a *fine* gram is the product of a weight and a milyem — or, for a profit figure, a
 * money amount divided by a rate — and nobody weighed it. The backend stores every one of them at
 * three decimals, so printing two here would round away a third of a hurda's margin on screen while
 * the report added up the untruncated figure.</p>
 *
 * <p>Empty string for null, like every pipe here: a profit that could not be computed is a blank
 * cell, never a `0,000` that reads as a sale which made nothing.</p>
 */
@Pipe({ name: 'fineGram' })
export class FineGramPipe implements PipeTransform {
  private readonly locale = inject(LOCALE_ID);

  /**
   * @param signed Prefix a gain with `+`, for a column where the direction is the point. Zero gets no
   *   sign: a cash line settles the fiş and earns nothing, and "+0,000" reads as a gain of none rather
   *   than as no gain at all.
   */
  transform(value: number | null | undefined, signed = false): string {
    if (!isFiniteAmount(value)) return '';

    const text = formatFineGrams(value, this.locale);

    return signed && value > 0 ? `+${text}` : text;
  }
}

/**
 * What something earned, in its own unit and signed: `{{ p.amount | earning: p.unit }}` →
 * `+0,054 has`, `+5,000 has gümüş`, `+100,00 €`.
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
 * A has figure with its metal: `{{ row.fine | fine: row.fineUnit }}` → `1,714 has`,
 * `45,000 has gümüş`; `{{ net.amount | fine: net.unit : true }}` → `+0,351 has`.
 *
 * <p>The template face of {@link formatFine}. Empty for a missing figure and for a unit that is not a
 * metal, like every pipe here — the caller says what an unknown has reads as.</p>
 */
@Pipe({ name: 'fine' })
export class FinePipe implements PipeTransform {
  private readonly locale = inject(LOCALE_ID);
  private readonly t = injectT();

  /**
   * @param signed Prefix a gain with `+`, for a difference whose direction is the point. A loss is
   *   signed by the formatter; a nought stays unsigned.
   */
  transform(
    value: number | null | undefined,
    unit: SettlementUnit | null | undefined,
    signed = false,
  ): string {
    if (!isFiniteAmount(value) || unit == null || !isMetalUnit(unit)) return '';

    const text = formatFine(value, unit, this.locale, this.t);

    return signed && value > 0 ? `+${text}` : text;
  }
}
