import { formatNumber } from '@angular/common';
import { inject, LOCALE_ID, Pipe, type PipeTransform } from '@angular/core';
import type { SettlementUnit } from '@core/api/models';

/**
 * The units a current account can be denominated in, in the order a jeweler thinks of them.
 *
 * Mirrors `Domain/Valuables/SettlementUnit.cs`. Kept as an explicit list rather than derived from
 * the generated enum object so the order is ours: lira first because almost everything settles in
 * it, gold next because that is the second register a shop actually runs, and the currencies it
 * merely accepts after.
 */
export const SETTLEMENT_UNITS: readonly SettlementUnit[] = [
  'TRY',
  'PureGoldGram',
  'USD',
  'EUR',
  'GBP',
  'PureSilverGram',
] as const;

/** Grams of fine metal, as opposed to money. */
const METAL_UNITS = new Set<SettlementUnit>(['PureGoldGram', 'PureSilverGram']);

export function isMetalUnit(unit: SettlementUnit): boolean {
  return METAL_UNITS.has(unit);
}

/**
 * Weights render at two decimals app-wide — see {@link GRAM_DIGITS_INFO}. Repeated rather than
 * imported so this file pulls nothing: it is the same rule, and the two would have to disagree by
 * someone editing one of them, which is what the comment is for.
 */
const GRAM_DIGITS = '1.2-2';

/**
 * Money renders a row at a time, so the formatters are kept — constructing one costs ~34µs against
 * ~0.5µs to reuse. Four currencies and a locale fixed for the tab, so this holds at most four.
 */
const FORMATTERS = new Map<string, Intl.NumberFormat>();

function currencyFormatter(locale: string, currency: string): Intl.NumberFormat {
  const key = `${locale}|${currency}`;
  let cached = FORMATTERS.get(key);

  if (!cached) {
    cached = new Intl.NumberFormat(locale, {
      style: 'currency',
      currency,
      currencyDisplay: 'narrowSymbol',
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    });
    FORMATTERS.set(key, cached);
  }

  return cached;
}

/**
 * An amount of money, in the unit it is denominated in, through the shared cache above.
 *
 * <p>Exported because {@link ValuableNamer.quantity} needs the identical string for a cash quantity —
 * it is the same money in the same locale — and it was building its own `Intl.NumberFormat` on every
 * call. That is ~34µs against ~0.5µs to reuse, and the POS basket names a quantity per row per change
 * detection, so it was the one caller that could actually feel it.</p>
 */
export function formatMoney(value: number, locale: string, currency: string): string {
  return currencyFormatter(locale, currency).format(value);
}

/**
 * Formats an amount in the unit it is actually denominated in.
 *
 * A current-account balance is not money or metal — it is whichever the row says, and a component
 * that guessed would print "20,00 ₺" over a twenty-gram gold debt. That is the single most expensive
 * mistake this screen can make, so the unit travels with the number everywhere and this is the one
 * place that reads it.
 *
 * ```html
 * {{ balance.balance | settlement: balance.unit }}     <!-- 12.450,00 ₺  ·  20,00 gr -->
 * {{ line.debit | settlement: unit : true }}           <!-- unsigned, for a borç/alacak column -->
 * ```
 */
@Pipe({ name: 'settlement' })
export class SettlementPipe implements PipeTransform {
  // `LOCALE_ID`, not `LanguageManager`: app.config provides the token from that signal, so they are
  // the same string, and it is the token the other two formatting pipes already read.
  private readonly locale = inject(LOCALE_ID);

  /** @param absolute Drop the sign — for a column whose heading already says the direction. */
  transform(value: number | null | undefined, unit: SettlementUnit, absolute = false): string {
    // Guarded on finite, not just NaN: these come from arithmetic over counts that can be zero, and
    // an empty cell is the honest answer for a balance that is not a number.
    if (value == null || !Number.isFinite(value)) return '';

    const amount = absolute ? Math.abs(value) : value;

    return isMetalUnit(unit)
      ? `${formatNumber(amount, this.locale, GRAM_DIGITS)} gr`
      : currencyFormatter(this.locale, unit).format(amount);
  }
}

/**
 * The colour a balance is drawn in: positive means the customer owes us, which is the one the shop
 * acts on.
 *
 * Colour never carries the meaning by itself — every caller prints the number and, where there is
 * room, the word. This only makes the debt findable while scanning a list on a phone.
 */
export function balanceToneClass(balance: number): string {
  if (balance > 0) return 'text-accent-error';
  if (balance < 0) return 'text-accent-success';
  return 'text-muted-color';
}
