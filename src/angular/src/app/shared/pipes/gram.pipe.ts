import { formatNumber } from '@angular/common';
import { inject, Pipe, PipeTransform } from '@angular/core';
import { LanguageManager } from '@core/i18n';

/**
 * Metal weights render at exactly two decimals app-wide. Exported because a few callers need the
 * raw `digitsInfo` rather than the pipe: `SummaryCard` feeds it to `DecimalPipe`, and code building
 * plain strings (not template bindings) goes through `formatGrams`.
 */
export const GRAM_DIGITS_INFO = '1.2-2';

/** Locale-aware gram formatting for non-template callers, where a pipe isn't reachable. */
export function formatGrams(value: number, locale: string): string {
  return formatNumber(value, locale, GRAM_DIGITS_INFO);
}

/**
 * Shorthand for: | number: '1.2-2'
 * Usage: {{ product.grossWeight | gram }}
 */
@Pipe({ name: 'gram' })
export class GramPipe implements PipeTransform {
  private readonly locale = inject(LanguageManager).currentLang;

  // Accepts string in addition to number because some NSwag-generated clients may
  // surface backend decimal fields as strings depending on serialiser configuration.
  transform(value: string | number | null | undefined): string {
    if (value == null) return '';
    const num = typeof value === 'string' ? Number(value) : value;
    return Number.isNaN(num) ? '' : formatGrams(num, this.locale());
  }
}
