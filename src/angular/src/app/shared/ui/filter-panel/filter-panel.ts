import { Component, computed, input, output, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormGroup } from '@angular/forms';
import { isFilterValueActive } from '@core/utils/form.utils';
import { injectT } from '@core/i18n';
import { BadgeModule } from 'primeng/badge';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { PanelModule } from 'primeng/panel';
import { map, startWith, switchMap } from 'rxjs';

@Component({
  selector: 'app-filter-panel',
  standalone: true,
  imports: [BadgeModule, PanelModule, ButtonModule, CardModule],
  templateUrl: './filter-panel.html',
})
export class FilterPanel {
  readonly filterForm = input.required<FormGroup>();
  readonly clearFilters = output<void>();
  protected readonly t = injectT();
  readonly collapsed = signal(true);

  private readonly activeCount$ = toObservable(this.filterForm).pipe(
    switchMap((form) => form.valueChanges.pipe(startWith(form.value))),
    map(
      (values: Record<string, unknown>) =>
        Object.values(values).filter(isFilterValueActive).length,
    ),
  );

  readonly activeCount = toSignal(this.activeCount$, { initialValue: 0 });
  protected readonly hasActiveFilters = computed(() => this.activeCount() > 0);

  protected onClearClick(event: MouseEvent): void {
    event.stopPropagation();
    this.clearFilters.emit();
  }
}
