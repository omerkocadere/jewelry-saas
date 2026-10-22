import { booleanAttribute, Component, input } from '@angular/core';
import { injectT } from '@core/i18n';
import { addDays, startOfToday } from 'date-fns';
import { ButtonDirective } from 'primeng/button';
import type { DatePicker } from 'primeng/datepicker';

/**
 * A date picker's footer of one-tap days — "Bugün", "Yarın", "3 gün sonra", "1 hafta önce" — and its
 * clear button, for the panel's single-day pickers. Goes in the picker's own `#buttonbar` template
 * (with `[showButtonBar]="true"`), handed the picker it serves:
 *
 * ```html
 * <p-datepicker #shipAfter [showButtonBar]="true" [minDate]="today" …>
 *   <ng-template #buttonbar>
 *     <app-date-presets [picker]="shipAfter" [days]="[0, 1, 3, 7]" />
 *   </ng-template>
 * </p-datepicker>
 * ```
 *
 * <p><b>A day is picked the way the picker's own "Today" picks one</b> — `createMonths` then
 * `onDateSelect` — so the form hears it through the picker, the popup closes, and a day outside the
 * picker's `minDate` / `maxDate` is refused; its button is shown disabled.</p>
 */
@Component({
  selector: 'app-date-presets',
  imports: [ButtonDirective],
  template: `
    <div class="flex w-full flex-wrap items-center gap-2">
      @for (offset of days(); track offset) {
        <button
          pButton
          type="button"
          size="small"
          severity="secondary"
          [outlined]="true"
          [disabled]="!selectable(offset)"
          (click)="pick($event, offset)"
        >
          {{ label(offset) }}
        </button>
      }
      @if (clearable()) {
        <button
          pButton
          type="button"
          size="small"
          severity="secondary"
          [text]="true"
          class="ms-auto"
          (click)="picker().onClearButtonClick($event)"
        >
          {{ t('common.clear') }}
        </button>
      }
    </div>
  `,
})
export class DatePresets {
  protected readonly t = injectT();

  /** The picker whose footer this is. */
  readonly picker = input.required<DatePicker>();

  /** The days offered, counted from today: 0 today, 1 tomorrow, -1 yesterday, 7 a week on. */
  readonly days = input.required<readonly number[]>();

  /** Off for a date that must always hold one. */
  readonly clearable = input(true, { transform: booleanAttribute });

  protected label(offset: number): string {
    if (offset === 0) return this.t('orderTracking.day.today');
    if (offset === 1) return this.t('orderTracking.day.tomorrow');
    if (offset === -1) return this.t('orderTracking.day.yesterday');
    const count = Math.abs(offset);
    const weeks = count % 7 === 0;
    const key = `orderTracking.day.${weeks ? 'weeks' : 'days'}${offset > 0 ? 'Ahead' : 'Ago'}`;
    return this.t(key, { count: weeks ? count / 7 : count });
  }

  protected selectable(offset: number): boolean {
    const date = addDays(startOfToday(), offset);
    return this.picker().isSelectable(date.getDate(), date.getMonth(), date.getFullYear(), false);
  }

  protected pick(event: Event, offset: number): void {
    const picker = this.picker();
    const date = addDays(startOfToday(), offset);
    picker.createMonths(date.getMonth(), date.getFullYear());
    picker.onDateSelect(event, {
      day: date.getDate(),
      month: date.getMonth(),
      year: date.getFullYear(),
      otherMonth: false,
      today: offset === 0,
      selectable: this.selectable(offset),
    });
  }
}
