import { Component, computed, input } from '@angular/core';
import { injectT } from '@core/i18n';
import { Message } from 'primeng/message';
import { ProgressBar } from 'primeng/progressbar';

/**
 * How a usage row paints at each severity.
 *
 * Both values are WHOLE — a complete class name and a complete CSS colour. Tailwind's scanner only
 * extracts literal strings from source, so a name assembled at runtime is never generated; and
 * PrimeNG spends ProgressBar's `color` straight into `[style.background]`, so anything that isn't a
 * real CSS colour is dropped by the parser. Neither failure raises anything — they just paint wrong.
 */
const TONE = {
  success: { text: 'text-accent-success', bar: 'var(--p-app-accent-success)' },
  warn: { text: 'text-accent-warn', bar: 'var(--p-app-accent-warn)' },
  error: { text: 'text-accent-error', bar: 'var(--p-app-accent-error)' },
} as const;

type UsageSeverity = keyof typeof TONE;

/**
 * A usage row: a label, the current-versus-limit figure, and a bar that turns as the limit nears.
 *
 * `limit` null/undefined means unlimited, matching the backend's `productLimit: int?`.
 *
 * One signal — `severity` — drives the figure's colour, the bar's colour and the message, so the
 * three cannot drift apart. It was two parallel enums, and both halves of the colour one were
 * broken: the figure's class was assembled (`'text-' + color() + '-500'`), which the Tailwind
 * scanner cannot see, so `text-emerald-500` and its siblings were never generated and the figure
 * carried no colour at all; and the bar was handed `'emerald'`, which is not a CSS colour keyword,
 * so a healthy bar quietly fell back to the theme's brand gold. Tokens now, not raw web colours —
 * the bar follows the scheme instead of staying a fixed hue in dark mode.
 */
@Component({
  selector: 'app-usage-indicator',
  imports: [ProgressBar, Message],
  templateUrl: './usage-indicator.html',
})
export class UsageIndicator {
  protected readonly t = injectT();

  readonly label = input.required<string>();
  readonly current = input.required<number>();
  readonly limit = input<number | null | undefined>(undefined);
  readonly unit = input<string>('');

  readonly isUnlimited = computed(() => this.limit() == null);

  readonly percentage = computed(() => {
    const limit = this.limit();
    if (limit == null) return 0;
    if (limit === 0) return 100;
    return Math.min(100, (this.current() / limit) * 100);
  });

  readonly isOverLimit = computed(() => {
    const limit = this.limit();
    return limit != null && this.current() > limit;
  });

  readonly isAtLimit = computed(() => {
    const limit = this.limit();
    return limit != null && this.current() === limit;
  });

  readonly isNearLimit = computed(() => {
    const percentage = this.percentage();
    return percentage >= 80 && percentage < 100 && !this.isOverLimit() && !this.isAtLimit();
  });

  /** A full limit is as final as an exceeded one, so both read as `error`. */
  readonly severity = computed<UsageSeverity>(() => {
    if (this.isOverLimit() || this.isAtLimit()) return 'error';
    if (this.isNearLimit()) return 'warn';
    return 'success';
  });

  readonly tone = computed(() => TONE[this.severity()]);

  readonly statusMessage = computed(() => {
    const limit = this.limit();
    if (limit == null) return '';
    if (this.isOverLimit()) {
      return this.t('usage.overLimit', { excess: this.current() - limit, unit: this.unit() });
    }
    if (this.isAtLimit()) {
      return this.t('usage.atLimit', { unit: this.unit() });
    }
    if (this.isNearLimit()) {
      return this.t('usage.nearLimit', { remaining: limit - this.current(), unit: this.unit() });
    }
    return '';
  });

  readonly displayText = computed(() =>
    this.isUnlimited()
      ? `${this.current()} ${this.unit()}`.trim()
      : `${this.current()} / ${this.limit()} ${this.unit()}`.trim(),
  );
}
