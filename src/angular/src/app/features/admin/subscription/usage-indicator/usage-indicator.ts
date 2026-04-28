import { Component, computed, input } from '@angular/core';
import { injectT } from '@core/i18n';
import { Message } from 'primeng/message';
import { ProgressBar } from 'primeng/progressbar';

/**
 * Usage Indicator Component
 *
 * Displays usage statistics with a progress bar.
 * Shows warnings when approaching or exceeding limits.
 *
 */
@Component({
  selector: 'app-usage-indicator',
  imports: [ProgressBar, Message],
  templateUrl: './usage-indicator.html',
  styleUrl: './usage-indicator.css',
})
export class UsageIndicator {
  // Translation function
  protected readonly t = injectT();

  // Input signals (Angular 21 pattern)
  // limit: null/undefined => unlimited (matches backend `productLimit: int?` semantics)
  readonly label = input.required<string>();
  readonly current = input.required<number>();
  readonly limit = input<number | null | undefined>(undefined);
  readonly unit = input<string>('');

  readonly isUnlimited = computed(() => this.limit() == null);

  // Computed values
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

  readonly severity = computed<'success' | 'warn' | 'error'>(() => {
    if (this.isOverLimit()) return 'error';
    if (this.isAtLimit()) return 'error'; // Limit doldu - error
    if (this.isNearLimit()) return 'warn';
    return 'success';
  });

  readonly color = computed<'emerald' | 'orange' | 'red'>(() => {
    if (this.isOverLimit() || this.isAtLimit()) return 'red'; // Tam dolu da kırmızı
    if (this.isNearLimit()) return 'orange';
    return 'emerald';
  });

  readonly statusMessage = computed(() => {
    if (this.isUnlimited()) {
      return '';
    }
    const limit = this.limit();
    if (limit == null) return '';
    if (this.isOverLimit()) {
      const excess = this.current() - limit;
      return this.t('usage.overLimit', { excess, unit: this.unit() });
    }
    if (this.isAtLimit()) {
      return this.t('usage.atLimit', { unit: this.unit() });
    }
    if (this.isNearLimit()) {
      const remaining = limit - this.current();
      return this.t('usage.nearLimit', { remaining, unit: this.unit() });
    }
    return '';
  });

  readonly displayText = computed(() => {
    if (this.isUnlimited()) {
      return `${this.current()} ${this.unit()}`;
    }
    return `${this.current()} / ${this.limit()} ${this.unit()}`.trim();
  });
}
