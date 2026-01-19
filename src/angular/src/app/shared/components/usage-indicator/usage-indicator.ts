import { Component, input, computed } from '@angular/core';
import { ProgressBar } from 'primeng/progressbar';
import { Message } from 'primeng/message';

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
  // Input signals (Angular 21 pattern)
  readonly label = input.required<string>();
  readonly current = input.required<number>();
  readonly limit = input.required<number>();
  readonly unit = input<string>('');

  // Computed values
  readonly percentage = computed(() => {
    const limit = this.limit();
    if (limit === -1) return 0; // Unlimited
    if (limit === 0) return 100;
    return Math.min(100, (this.current() / limit) * 100);
  });

  readonly isUnlimited = computed(() => this.limit() === -1);

  readonly isOverLimit = computed(() => {
    const limit = this.limit();
    return limit !== -1 && this.current() > limit;
  });

  readonly isAtLimit = computed(() => {
    const limit = this.limit();
    return limit !== -1 && this.current() === limit;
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
      return 'Sınırsız';
    }
    if (this.isOverLimit()) {
      const excess = this.current() - this.limit();
      return `Limit aşıldı! ${excess} fazla ${this.unit()} var. Yeni eklemek için önce silme yapın veya planınızı yükseltin.`;
    }
    if (this.isAtLimit()) {
      return `Limit doldu! Yeni ${this.unit()} eklemek için önce silme yapın veya planınızı yükseltin.`;
    }
    if (this.isNearLimit()) {
      const remaining = this.limit() - this.current();
      return `Limite yaklaşıyorsunuz. ${remaining} ${this.unit()} kaldı.`;
    }
    return '';
  });

  readonly displayText = computed(() => {
    if (this.isUnlimited()) {
      return `${this.current()} ${this.unit()}`;
    }
    return `${this.current()} / ${this.limit()} ${this.unit()}`;
  });
}
