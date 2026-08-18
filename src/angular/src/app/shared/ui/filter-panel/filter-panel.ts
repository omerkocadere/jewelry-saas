import { DecimalPipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state';
import { FileDownloadHelper, TableState, ToastHelper } from '@core/ui';
import { Badge } from 'primeng/badge';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Panel } from 'primeng/panel';
import { Tooltip } from 'primeng/tooltip';
import { Observable } from 'rxjs';

// The declarables, not their NgModules: eight screens render this panel, and anything the modules
// re-export would ride along in each of their chunks unused.
@Component({
  selector: 'app-filter-panel',
  imports: [Badge, Panel, ButtonDirective, Card, Tooltip, DecimalPipe],
  templateUrl: './filter-panel.html',
})
export class FilterPanel {
  private readonly destroyRef = inject(DestroyRef);
  private readonly toast = inject(ToastHelper);
  private readonly fileDownload = inject(FileDownloadHelper);

  protected readonly tableState = inject(TableState);
  protected readonly t = injectT();
  /**
   * Collapses these three actions to icon-only below 768px. A signal rather than a Tailwind class
   * because `iconOnly` is a PrimeNG input that resizes the button, which no class can reproduce.
   *
   * 768 here and `lg:` (1024) on the product-list toolbar look inconsistent and are not: each row
   * collapses where its own content stops fitting. Measured at 768/900/1023 — this panel's three
   * `small` buttons keep their labels with zero overflow, while the toolbar's four full-size ones
   * overflowed by 27px. Moving either to the other's breakpoint makes that one worse.
   */
  protected readonly isMobile = inject(NavigationStore).isMobile;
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

  protected onRefreshClick(e: Event): void {
    e.stopPropagation();
    // `refresh()` and not `reload()` or `retry()`: what this button should do depends on how the
    // screen renders, and only the state knows that. It keeps the page on a paginated table and
    // restarts an infinite-scroll grid at page one — see TableState.refresh.
    this.tableState.refresh();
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
          const name = this.exportFileName();
          this.fileDownload.saveAs(blob, typeof name === 'function' ? name() : name);
          this.exporting.set(false);
        },
        error: () => this.exporting.set(false),
      });
  }
}
