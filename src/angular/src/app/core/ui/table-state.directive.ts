import { Directive, effect, inject, input } from '@angular/core';
import { Table } from 'primeng/table';

/**
 * Gives the PrimeNG table instance to its `TableState`, which needs it for `reset()` — only
 * `Table.reset()` clears PrimeNG's sort arrow. Everything else is a signal binding.
 *
 * ```html
 * <p-table [appTableState]="productsTable" …>
 * ```
 */
@Directive({ selector: 'p-table[appTableState]' })
export class TableStateDirective {
  private readonly table = inject(Table);

  // Typed by what it uses, not by `TableState<TDto>` — the DTO generic would force every
  // consumer's table into one type parameter for no reason.
  readonly appTableState = input.required<{ attachTable: (table: Table) => void }>();

  constructor() {
    effect(() => this.appTableState().attachTable(this.table));
  }
}
