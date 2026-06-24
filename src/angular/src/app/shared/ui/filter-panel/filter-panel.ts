import { DOCUMENT } from '@angular/common';
import { Component, DestroyRef, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { injectT } from '@core/i18n';
import { TableState, ToastHelper } from '@core/ui';
import { BadgeModule } from 'primeng/badge';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { PanelModule } from 'primeng/panel';
import { TooltipModule } from 'primeng/tooltip';
import { Observable } from 'rxjs';

@Component({
  selector: 'app-filter-panel',
  imports: [BadgeModule, PanelModule, ButtonModule, CardModule, TooltipModule],
  templateUrl: './filter-panel.html',
})
export class FilterPanel {
  private readonly document = inject(DOCUMENT);
  private readonly destroyRef = inject(DestroyRef);
  private readonly toast = inject(ToastHelper);

  protected readonly tableState = inject(TableState);
  protected readonly t = injectT();
  protected readonly collapsed = signal(true);
  protected readonly hasActiveFilters = computed(() => this.tableState.activeFilterCount() > 0);
  protected readonly exporting = signal(false);

  readonly exportFn = input<(() => Observable<Blob>) | undefined>(undefined);
  /**
   * File name for the downloaded export. Accepts a factory so callers can stamp a fresh
   * timestamp at click time — a plain string (or a `computed`) would freeze the value at
   * first render. Resolved in `onExportClick`.
   */
  readonly exportFileName = input<string | (() => string)>('export.xlsx');

  protected onReloadClick(e: Event): void {
    e.stopPropagation();
    this.tableState.reload();
  }

  protected onClearClick(e: Event): void {
    e.stopPropagation();
    this.tableState.reset();
  }

  protected onExportClick(e: MouseEvent): void {
    e.stopPropagation();
    const fn = this.exportFn();
    if (!fn || this.exporting()) return;

    if (this.tableState.totalCount() > 10_000) {
      this.toast.warn(this.t('export.limitExceeded', { limit: '10.000' }));
      return;
    }

    this.exporting.set(true);
    fn()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (blob) => {
          const url = URL.createObjectURL(blob);
          const a = this.document.createElement('a');
          a.href = url;
          const name = this.exportFileName();
          a.download = typeof name === 'function' ? name() : name;
          this.document.body.appendChild(a);
          a.click();
          a.remove();
          setTimeout(() => URL.revokeObjectURL(url), 1000);
          this.exporting.set(false);
        },
        error: () => this.exporting.set(false),
      });
  }
}
