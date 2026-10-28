import { formatDate } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { OrderTrackingReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import {
  ChartCard,
  EmptyState,
  type MultiSeriesConfig,
  type SingleSeriesConfig,
} from '@shared/ui';
import { parseDay } from '@shared/utils/date-range';

/**
 * Days to the carrier: how the period's parcels spread, said in words above the bars, and week by week across the
 * whole stored history — whether the workshop is getting faster or slower.
 */
@Component({
  selector: 'app-report-shipping',
  imports: [ChartCard, EmptyState],
  templateUrl: './shipping-section.html',
})
export class ShippingSection {
  readonly report = input.required<OrderTrackingReportDto>();
  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);

  protected readonly shipping = computed(() => this.report().shipping);

  protected readonly distributionConfig = computed<SingleSeriesConfig>(() => ({
    title: this.t('orderTracking.reports.chart.shipDays'),
    type: 'bar',
    data: this.shipping().distribution.map((row) => ({
      label: this.t('orderTracking.reports.days', { days: row.days }),
      value: row.orders,
    })),
  }));

  protected readonly weeksConfig = computed<MultiSeriesConfig>(() => {
    const weeks = this.shipping().weeks;

    return {
      title: this.t('orderTracking.reports.chart.shipWeeks'),
      type: 'line',
      categories: weeks.map((week) =>
        this.t('orderTracking.reports.weekOf', {
          date: formatDate(parseDay(week.weekStart), 'd MMM', this.locale),
        }),
      ),
      series: [
        { name: this.t('orderTracking.reports.series.median'), data: weeks.map((w) => w.medianDays) },
        { name: this.t('orderTracking.reports.series.p90'), data: weeks.map((w) => w.p90Days) },
      ],
    };
  });
}
