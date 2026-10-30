import { DecimalPipe, PercentPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { OrderTrackingReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { EmptyState } from '@shared/ui';
import { TableModule } from 'primeng/table';
import { share } from './report-charts';

/**
 * Why the period's sales were cancelled: each reason with its orders and its share of the cancels — the tenant's own
 * reasons, and ikas's. Each reason is a link to its orders in the list, the same filter the list's box makes. The
 * orders add up to the period's cancelled figure, so this and the summary above never disagree.
 */
@Component({
  selector: 'app-report-cancellations',
  imports: [DecimalPipe, EmptyState, PercentPipe, RouterLink, TableModule],
  templateUrl: './cancellations-section.html',
})
export class CancellationsSection {
  readonly report = input.required<OrderTrackingReportDto>();
  protected readonly t = injectT();

  protected readonly reasons = computed(() => {
    const reasons = this.report().cancelReasons;
    const cancelled = reasons.reduce((sum, reason) => sum + reason.orders, 0);
    return reasons.map((reason) => ({ ...reason, share: share(reason.orders, cancelled) }));
  });
}
