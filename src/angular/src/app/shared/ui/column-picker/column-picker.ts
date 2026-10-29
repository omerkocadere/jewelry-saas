import { Component, computed, input } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { injectT } from '@core/i18n';
import { Checkbox } from 'primeng/checkbox';
import { Select } from 'primeng/select';
import type { ColumnChoice } from './column-choice';

/**
 * "Sütunlar": the box a table's optional columns are shown and hidden from, with a tick for all of them.
 *
 * <p>Says "Sütunlar" whatever is ticked: twenty column names would not fit the box, and what the box is for is
 * opening the list.</p>
 */
@Component({
  selector: 'app-column-picker',
  imports: [Checkbox, FormsModule, Select],
  template: `
    @let label = t('common.columns');
    <p-select
      [ngModel]="choice().ticked()"
      (ngModelChange)="choice().set($event)"
      [options]="choice().options()"
      optionLabel="label"
      optionValue="key"
      [multiple]="true"
      [checkmark]="true"
      [filter]="true"
      filterLocale="en"
      [placeholder]="label"
      [ariaLabel]="label"
      [style]="{ 'min-width': '160px' }"
    >
      <ng-template #selectedItem>{{ label }}</ng-template>
      <ng-template #header let-headerClass="class">
        <div [class]="headerClass" class="flex items-center gap-2">
          <p-checkbox
            [inputId]="toggleAllId"
            [ngModel]="allShown()"
            (ngModelChange)="showAll($event)"
            [binary]="true"
            [indeterminate]="someShown()"
          />
          <label [for]="toggleAllId" class="text-sm">{{ t('common.selectAll') }}</label>
        </div>
      </ng-template>
    </p-select>
  `,
})
export class ColumnPicker {
  readonly choice = input.required<ColumnChoice>();

  protected readonly t = injectT();

  private static nextId = 0;
  protected readonly toggleAllId = `column-picker-all-${ColumnPicker.nextId++}`;

  /** The toggle-all, measured against what is offered — never against what was saved. */
  protected readonly allShown = computed(
    () => this.choice().shown().size === this.choice().options().length,
  );
  protected readonly someShown = computed(
    () => this.choice().shown().size > 0 && !this.allShown(),
  );

  protected showAll(show: boolean): void {
    this.choice().set(show ? this.choice().options().map((c) => c.key) : []);
  }
}
