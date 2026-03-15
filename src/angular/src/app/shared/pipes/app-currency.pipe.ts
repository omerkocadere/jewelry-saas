import { inject, Pipe, PipeTransform } from '@angular/core';
import { LanguageService } from '@core/i18n';

/**
 * Shorthand for: | currency: code : 'symbol-narrow' : '1.2-2'
 * Usage: {{ price | appCurrency: currencyCode }}
 */
@Pipe({ name: 'appCurrency' })
export class AppCurrencyPipe implements PipeTransform {
  private readonly locale = inject(LanguageService).currentLang;

  // Accepts string in addition to number because some NSwag-generated clients may
  // surface backend decimal fields as strings depending on serialiser configuration.
  transform(value: string | number | null | undefined, currencyCode?: string | null): string {
    if (value == null) return '';
    const num = typeof value === 'string' ? Number(value) : value;
    if (Number.isNaN(num)) return '';
    return new Intl.NumberFormat(this.locale(), {
      style: 'currency',
      currency: currencyCode ?? 'TRY',
      currencyDisplay: 'narrowSymbol',
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(num);
  }
}
