import { formatDate } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { Popover } from 'primeng/popover';
import { Tooltip } from 'primeng/tooltip';
import { formatDay, parseDay } from '@shared/utils/date-range';
import { shiftDay, toUtcDate, utcToday } from '../report-day';

/**
 * Which day the owner's panel is reading: one step back, one step forward, or any day off a calendar.
 *
 * **It emits a day and navigates nowhere.** The page owns the address bar, so that a chosen day is a
 * link — one that can be opened again, sent to someone, and left with the back button.
 *
 * **Today is `null`, in and out.** The page reads today live and every earlier day as of its end;
 * stepping forward onto today therefore emits `null` rather than today's date, and the forward arrow
 * stops there. There is no report as of tomorrow.
 *
 * Three controls in the width of a date, because on a phone this shares a row with the store picker:
 * the arrows are icon-only, and the date between them is the button that opens the calendar.
 */
@Component({
  selector: 'app-day-navigator',
  host: { class: 'flex items-center' },
  imports: [ButtonDirective, DatePicker, FormsModule, Popover, Tooltip],
  template: `
    <button
      pButton
      iconOnly
      type="button"
      severity="secondary"
      [text]="true"
      [attr.aria-label]="t('reports.day.previous')"
      [pTooltip]="t('reports.day.previous')"
      tooltipPosition="bottom"
      (click)="step(-1)"
    >
      <i class="pi pi-chevron-left"></i>
    </button>

    <!-- The day itself is the button: it says which day is on screen and opens the calendar. -->
    <button
      pButton
      type="button"
      severity="secondary"
      [outlined]="true"
      class="whitespace-nowrap"
      [attr.aria-label]="t('reports.day.pick')"
      (click)="calendar.toggle($event)"
    >
      <i class="pi pi-calendar" aria-hidden="true"></i>
      {{ label() }}
    </button>

    <button
      pButton
      iconOnly
      type="button"
      severity="secondary"
      [text]="true"
      [attr.aria-label]="t('reports.day.next')"
      [pTooltip]="t('reports.day.next')"
      tooltipPosition="bottom"
      [disabled]="day() === null"
      (click)="step(1)"
    >
      <i class="pi pi-chevron-right"></i>
    </button>

    <p-popover #calendar>
      <!-- The popover's own content template, not plain content between its tags: projected content
           is built with the page and kept while the popover is shut, so the landing page carried a
           whole calendar nobody had opened. A template is built when the popover opens and dropped
           when it closes — and so always opens on the month of the day on screen. -->
      <ng-template #content>
        <!-- selectOtherMonths: PrimeNG draws the neighbouring month's days and, by default, leaves
             them dead. Opened on the first of a month, the first cell is yesterday — pressed,
             nothing happens, and nothing says why. maxDate: a day that has not come has no report. -->
        <p-datepicker
          [inline]="true"
          [ngModel]="picked()"
          [maxDate]="latest()"
          [selectOtherMonths]="true"
          (ngModelChange)="choose($event); calendar.hide()"
        />

        @if (day() !== null) {
          <div class="flex justify-end pt-2">
            <button
              pButton
              type="button"
              size="small"
              severity="secondary"
              [text]="true"
              (click)="dayChange.emit(null); calendar.hide()"
            >
              {{ t('reports.day.backToToday') }}
            </button>
          </div>
        }
      </ng-template>
    </p-popover>
  `,
})
export class DayNavigator {
  /** The day on screen — `YYYY-MM-DD`, or `null` for today, read live. */
  readonly day = input.required<string | null>();

  /** A day that has ended, or `null` for today. */
  readonly dayChange = output<string | null>();

  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /** "Bugün", or the day's date — with its year only once that is not this one. */
  protected readonly label = computed(() => {
    const day = this.day();

    if (day === null) return this.t('reports.today.title');

    const sameYear = day.slice(0, 4) === utcToday().slice(0, 4);

    // Through `toUtcDate`, never the bare string — which the formatter would read in the reader's
    // own zone and print as the day before.
    return formatDate(toUtcDate(day), sameYear ? 'd MMM' : 'd MMM yyyy', this.locale, 'UTC');
  });

  /**
   * The day on screen, as the calendar wants it.
   *
   * The picker draws and returns dates in the reader's own zone, and the report counts UTC days.
   * What crosses between them is the date on the face of the calendar and nothing else
   * (`parseDay` / `formatDay`), so the 3rd is the 3rd in Istanbul and in Lisbon.
   */
  protected readonly picked = computed(() => parseDay(this.day() ?? utcToday()));

  /** The last day the calendar offers: today, as the server counts it. */
  protected readonly latest = computed(() => {
    // Read for the dependency alone: the page stays open across midnight, and each step is a chance
    // to notice that today has moved.
    this.day();

    return parseDay(utcToday());
  });

  protected step(days: number): void {
    this.emit(shiftDay(this.day() ?? utcToday(), days));
  }

  protected choose(picked: Date | null): void {
    const day = formatDay(picked);

    if (day) this.emit(day);
  }

  /** Today, and anything past it, leaves as `null`: the page's word for "live". */
  private emit(day: string): void {
    this.dayChange.emit(day < utcToday() ? day : null);
  }
}
