import { DatePipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { injectT } from '@core/i18n';

/**
 * An order's call-back day as the list and the drawer say it: the phone, the day, and how far it is — red once it is
 * overdue, blue today, quiet while it is still ahead. The distance is the server's (counted on the tenant's day), never
 * worked out from the browser's clock.
 */
@Component({
  selector: 'app-call-back-day',
  imports: [DatePipe],
  template: `
    <span
      class="inline-flex shrink-0 items-center gap-1 text-sm whitespace-nowrap tabular-nums"
      [class]="tone()"
    >
      <i class="pi pi-phone" aria-hidden="true"></i>
      {{ day() | date: 'dd.MM' }}
      @if (!compact() || inDays() <= 0) {
        · {{ distance() }}
      }
    </span>
  `,
})
export class CallBackDay {
  protected readonly t = injectT();

  /** The day, `yyyy-MM-dd`. */
  readonly day = input.required<string>();

  /** Days from today to the day: 0 is today, negative is overdue. */
  readonly inDays = input.required<number>();

  /** For a narrow line: a day still ahead is just its date — only today and overdue say how far, and in words. */
  readonly compact = input(false);

  protected readonly tone = computed(() => {
    const days = this.inDays();
    if (days < 0) return 'text-accent-error font-medium';
    return days === 0 ? 'text-accent-info font-medium' : 'text-muted-color';
  });

  protected readonly distance = computed(() => {
    const days = this.inDays();
    if (days < 0) return this.t('orderTracking.call.in.overdue', { count: -days });
    if (days === 0) return this.t('orderTracking.call.in.today');
    return days === 1
      ? this.t('orderTracking.call.in.tomorrow')
      : this.t('orderTracking.call.in.later', { count: days });
  });
}
