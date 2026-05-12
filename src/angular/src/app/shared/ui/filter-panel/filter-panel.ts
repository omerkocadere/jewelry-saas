import { Component, computed, inject, signal } from '@angular/core';
import { TableState } from '@core/ui';
import { injectT } from '@core/i18n';
import { BadgeModule } from 'primeng/badge';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { PanelModule } from 'primeng/panel';

/**
 * Collapsible filter shell. Reads everything (form badge count, minLength warning,
 * reset action) from the parent's `TableState` via DI — parent only needs
 * `providers: [TableState]` and `tableState.withFilter(form)` in `ngOnInit`.
 */
@Component({
  selector: 'app-filter-panel',
  imports: [BadgeModule, PanelModule, ButtonModule, CardModule],
  templateUrl: './filter-panel.html',
})
export class FilterPanel {
  protected readonly tableState = inject(TableState);
  protected readonly t = injectT();
  protected readonly collapsed = signal(true);
  protected readonly hasActiveFilters = computed(() => this.tableState.activeFilterCount() > 0);

  protected onClearClick(e: Event): void {
    e.stopPropagation();
    this.tableState.reset();
  }
}
