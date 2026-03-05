import { inject, LOCALE_ID, Pipe, PipeTransform } from '@angular/core';

/**
 * Shorthand for: | currency: code : 'symbol-narrow' : '1.2-2'
 * Usage: {{ price | appCurrency: currencyCode }}
 */
@Pipe({ name: 'appCurrency' })
export class AppCurrencyPipe implements PipeTransform {
  private readonly locale = inject(LOCALE_ID);

  transform(value: number | null | undefined, currencyCode?: string | null): string {
    if (value == null) return '';
    return new Intl.NumberFormat(this.locale, {
      style: 'currency',
      currency: currencyCode ?? 'TRY',
      currencyDisplay: 'narrowSymbol',
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(value);
  }
}
