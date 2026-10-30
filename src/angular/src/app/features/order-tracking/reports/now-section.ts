import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import type { OrderTrackingReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ChartCard, EmptyState, Explain, MetricTile, type SingleSeriesConfig } from '@shared/ui';
import { bucketWaiting } from './report-charts';

/**
 * The tenant as it stands today, whatever the period: what came in, what is still here and for how long, and where the
 * workshop's pieces stand.
 */
@Component({
  selector: 'app-report-now',
  imports: [ChartCard, CurrencyPipe, DecimalPipe, EmptyState, Explain, MetricTile],
  templateUrl: './now-section.html',
})
export class NowSection {
  readonly report = input.required<OrderTrackingReportDto>();
  protected readonly t = injectT();

  protected readonly now = computed(() => this.report().now);

  protected readonly waitingConfig = computed<SingleSeriesConfig>(() => ({
    title: this.t('orderTracking.reports.chart.waiting'),
    type: 'bar',
    data: bucketWaiting(this.now().waitingByDays).map((bucket) => ({
      label:
        bucket.to === null
          ? this.t('orderTracking.reports.bucketOpen', { from: bucket.from })
          : this.t('orderTracking.reports.bucket', { from: bucket.from, to: bucket.to }),
      value: bucket.value,
    })),
  }));

  /** Sideways: stage names are the tenant's own words, and would turn on their side under upright columns. */
  protected readonly stagesConfig = computed<SingleSeriesConfig>(() => ({
    title: this.t('orderTracking.reports.chart.stages'),
    type: 'bar',
    horizontal: true,
    data: this.now().stages.map((stage) => ({
      label: stage.name ?? this.t('orderTracking.reports.noStage'),
      value: stage.pieces,
    })),
  }));

  /** A chart only when some piece of an open order stands somewhere — the stages alone, all at 0, draw nothing. */
  protected readonly hasPieces = computed(() =>
    this.now().stages.some((stage) => stage.pieces > 0),
  );

  /** The stages whose pieces have stood longest, with how long — the line under the workshop chart. */
  protected readonly stageAges = computed(() =>
    this.now()
      .stages.filter((stage) => stage.oldestDays !== null && stage.pieces > 0)
      .map((stage) => ({ name: stage.name ?? '', days: stage.oldestDays! })),
  );
}
