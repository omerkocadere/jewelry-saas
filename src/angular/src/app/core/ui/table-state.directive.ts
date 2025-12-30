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
  selector: 'p-table[tableState]',
  standalone: true
})
export class TableStateDirective implements AfterViewInit {
  private readonly table = inject(Table);
  
  @Input() tableState!: TableState<any>;

  ngAfterViewInit(): void {
    if (this.tableState) {
      this.tableState.withTableRef(this.table);
    }
  }
}
