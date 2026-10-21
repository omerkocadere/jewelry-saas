import { DecimalPipe, NgTemplateOutlet } from '@angular/common';
import {
  booleanAttribute,
  Component,
  computed,
  ElementRef,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state';
import { TableState } from '@core/ui';
import { Badge } from 'primeng/badge';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Panel } from 'primeng/panel';
import { Tooltip } from 'primeng/tooltip';
import { Observable } from 'rxjs';
import { ExportButton } from '../export-button/export-button';

// The declarables, not their NgModules: eight screens render this panel, and anything the modules
// re-export would ride along in each of their chunks unused.
@Component({
  selector: 'app-filter-panel',
  imports: [
    Badge,
    Panel,
    ButtonDirective,
    Card,
    Tooltip,
    DecimalPipe,
    NgTemplateOutlet,
    ExportButton,
  ],
  templateUrl: './filter-panel.html',
})
export class FilterPanel {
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
  protected readonly hasActiveFilters = computed(() => this.tableState.activeFilterCount() > 0);
  protected readonly loading = computed(() => this.tableState.status() === 'loading');

  /** Folded by default; the reader opens it from the header. */
  protected readonly collapsed = signal(true);

  /**
   * After the refresh button has refreshed the table. For a screen that keeps something beside the
   * table which the same click must re-read — counts, a "today" a page left open overnight would
   * otherwise keep.
   */
  readonly refreshed = output<void>();

  /**
   * A few words beside the record count — what the list shows that is chosen inside the folded panel,
   * such as the ikas list's period on a phone. Without it a folded panel hides which window is listed.
   */
  readonly summary = input<string>();

  /**
   * Seats the `[filterBar]` in the header row, right after the count and before the buttons, once the
   * card is wide enough for all three; narrower it keeps the line of its own. For a bar that is one control —
   * a bar of several (the ikas list's search and its periods) would not fit a header's line.
   */
  readonly barInline = input(false, { transform: booleanAttribute });

  readonly exportFn = input<(() => Observable<Blob>) | undefined>(undefined);
  /**
   * File name for the downloaded export. Accepts a factory so callers can stamp a fresh
   * timestamp at click time — a plain string (or a `computed`) would freeze the value at
   * first render.
   */
  readonly exportFileName = input<string | (() => string)>('export.xlsx');

  constructor() {
    // The boxes this panel holds are the ones typed into: the table waits out a keystroke, not a pick.
    this.tableState.watchTyping(inject<ElementRef<HTMLElement>>(ElementRef).nativeElement);
  }

  protected onRefreshClick(e: Event): void {
    e.stopPropagation();
    // `refresh()` and not `reload()` or `retry()`: what this button should do depends on how the
    // screen renders, and only the state knows that. It keeps the page on a paginated table and
    // restarts an infinite-scroll grid at page one — see TableState.refresh.
    this.tableState.refresh();
    this.refreshed.emit();
  }

  protected onClearClick(e: Event): void {
    e.stopPropagation();
    this.tableState.reset();
  }
}
