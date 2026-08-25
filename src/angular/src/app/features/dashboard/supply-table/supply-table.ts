import { DecimalPipe } from '@angular/common';
import { Component, input } from '@angular/core';
import { injectT } from '@core/i18n';
import { CardHeader, EmptyState } from '@shared/ui';
import { CardModule } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import type { CoverageRow, CoverageStatus } from '../stock-coverage';

/**
 * PrimeNG's four `p-tag` severities, mapped to the four states. `stalled` takes `danger` rather than
 * `warn`: a category that sold nothing in three months is the worse problem, not the milder one.
 */
const STATUS_SEVERITY: Record<CoverageStatus, 'success' | 'info' | 'warn' | 'danger'> = {
  critical: 'warn',
  healthy: 'success',
  overstocked: 'info',
  stalled: 'danger',
};

/** Every tag ships an icon as well as a colour — never colour alone. */
const STATUS_ICON: Record<CoverageStatus, string> = {
  critical: 'pi pi-arrow-down',
  healthy: 'pi pi-check',
  overstocked: 'pi pi-arrow-up',
  stalled: 'pi pi-pause',
};

/**
 * How long each category's shelf lasts at the rate it has been selling.
 *
 * Rows arrive already ordered and classified by {@link computeCoverage} — the same function the
 * alert strip counts from, so the strip can never disagree with the table it points at.
 */
@Component({
  selector: 'app-supply-table',
  imports: [EmptyState, CardModule, CardHeader, TableModule, TagModule, DecimalPipe],
  templateUrl: './supply-table.html',
})
export class SupplyTable {
  readonly rows = input.required<CoverageRow[]>();

  protected readonly t = injectT();

  // Methods rather than the two maps exposed directly: `p-table`'s body context is untyped, so a
  // template `severity[item.status]` indexes a Record with `any` and fails strict template checking.
  protected severity(status: CoverageStatus) {
    return STATUS_SEVERITY[status];
  }

  protected icon(status: CoverageStatus): string {
    return STATUS_ICON[status];
  }
}
