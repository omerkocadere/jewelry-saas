import { formatNumber } from '@angular/common';
import { inject, LOCALE_ID, Pipe, PipeTransform } from '@angular/core';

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
  // `LOCALE_ID`, not `LanguageManager`: app.config provides the token *from* that signal, so they
  // are the same string, and this is the token 11 other files already read.
  private readonly locale = inject(LOCALE_ID);

  // Guarded on *finite*, not just NaN: these values come from arithmetic (a total over a count that
  // can be zero), and `formatNumber` renders every non-finite number as "∞" — an empty cell is the
  // honest answer for a weight that isn't one.
  transform(value: number | null | undefined): string {
    if (value == null || !Number.isFinite(value)) return '';
    return formatGrams(value, this.locale);
  }
}
