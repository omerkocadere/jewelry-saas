import { AfterViewInit, Directive, inject, Input } from '@angular/core';
import { Table } from 'primeng/table';
import { TableState } from '@core/ui';

/**
 * Directive to automatically bind TableState to PrimeNG Table component.
 * Eliminates the need for manual ViewChild + ngAfterViewInit in each component.
 *
 * Usage:
 * <p-table [tableState]="productsTable" ...>
 */
@Directive({
  selector: 'p-table[appTableState]',
})
export class TableStateDirective implements AfterViewInit {
  private readonly table = inject(Table);

  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  @Input('appTableState') tableState!: TableState<any>;

  ngAfterViewInit(): void {
    if (this.tableState) {
      this.tableState.withTableRef(this.table);
    }
  }
}
