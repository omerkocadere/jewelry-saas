import type { DisplayCurrency } from '@core/api/models';
import { inject, LOCALE_ID, Pipe, PipeTransform } from '@angular/core';

/**
 * Constructing an `Intl.NumberFormat` costs ~34µs against ~0.5µs to reuse one, and money renders a
 * cell at a time, so the instances are kept. `DisplayCurrency` has three values and the locale is
 * fixed for the tab — `setLanguage()` reloads — so this holds at most three entries.
 */
const FORMATTERS = new Map<string, Intl.NumberFormat>();

function formatter(locale: string, currency: DisplayCurrency): Intl.NumberFormat {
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
 * Shorthand for: | currency: code : 'symbol-narrow' : '1.2-2'
 * Usage: {{ price | appCurrency: currencyCode }}
 *
 * `Intl`, not `@angular/common`'s `formatCurrency`: the narrow symbol that shorthand names can only
 * be obtained from `getCurrencySymbol`, which Angular 22 deprecates with the note "Angular
 * recommends relying on the `Intl` API for i18n" — as it does for the whole locale-data getter
 * family. Output is identical either way (checked across the three locales × three currencies).
 */
@Pipe({ name: 'appCurrency' })
export class AppCurrencyPipe implements PipeTransform {
  // `LOCALE_ID`, not `LanguageManager`: app.config provides the token *from* that signal, so they
  // are the same string, and this is the token 11 other files already read.
  private readonly locale = inject(LOCALE_ID);

  // Guarded on *finite*, not just NaN: these values come from arithmetic (a total over a count that
  // can be zero), and Intl renders NaN as "NaN" and infinities as "∞" — an empty cell is the honest
  // answer for a price that isn't one.
  //
  // `DisplayCurrency`, not `string`: `Intl.NumberFormat` throws `RangeError` on a code it doesn't
  // recognise, and thrown inside change detection that tears down the whole view rather than one
  // cell. The app's generated `CurrencyCode` (`HAS_ALTIN`, `EUR_TRY`, …) is assignable to `string` and
  // every member of it would throw, so the narrower type is what makes that unrepresentable.
  transform(value: number | null | undefined, currencyCode?: DisplayCurrency | null): string {
    if (value == null || !Number.isFinite(value)) return '';
    return formatter(this.locale, currencyCode ?? 'TRY').format(value);
  }
}
