import { formatDate } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { OrderTrackingReportDto, ReportDayDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import {
  ChartCard,
  EmptyState,
  type MultiSeriesConfig,
  type SingleSeriesConfig,
} from '@shared/ui';
import { parseDay } from '@shared/utils/date-range';
import { SelectButton } from 'primeng/selectbutton';
import { foldWeeks, lossRate, trendGrain } from './report-charts';

type Metric = 'orders' | 'revenue';

/**
 * How the period sold: the trend beside last year, the channels' share and their own trends, and how each payment
 * method fared — what it brought, and how much of it came to nothing.
 */
@Component({
  selector: 'app-report-sales',
  imports: [ChartCard, EmptyState, FormsModule, SelectButton],
  templateUrl: './sales-section.html',
})
export class SalesSection {
  readonly report = input.required<OrderTrackingReportDto>();
  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);

  protected readonly metric = signal<Metric>('orders');

  protected readonly metricOptions = computed(() =>
    (['orders', 'revenue'] as const).map((value) => ({
      value,
      label: this.t(`orderTracking.reports.metric.${value}`),
    })),
  );

  protected readonly hasOrders = computed(
    () => this.report().current.placed > 0 || this.report().current.revenueOrders > 0,
  );

  /** Days for a short window, Monday weeks for a long one — the same grain for every series. */
  private readonly series = computed(() => {
    const days = this.report().days;
    const grain = trendGrain(days);
    const points = grain === 'day' ? days : foldWeeks(days);
    return {
      points,
      // A week is named by its Monday, said as a week: "19 Eki" bare under a weekly bar reads as a day.
      categories: points.map((point) => {
        const date = formatDate(parseDay(point.day), 'd MMM', this.locale);
        return grain === 'day' ? date : this.t('orderTracking.reports.weekOf', { date });
      }),
    };
  });

  private value(point: ReportDayDto, metric: Metric): number {
    return metric === 'orders' ? point.webOrders + point.whatsAppOrders : point.revenue;
  }

  protected readonly trendConfig = computed<MultiSeriesConfig>(() => {
    const metric = this.metric();
    const { points, categories } = this.series();

    return {
      title: this.t(`orderTracking.reports.chart.trend.${metric}`),
      type: 'area',
      categories,
      labelSeries: [0],
      series: [
        { name: this.t('orderTracking.reports.series.current'), data: points.map((p) => this.value(p, metric)) },
        {
          name: this.t('orderTracking.reports.series.lastYear'),
          data: points.map((p) => (metric === 'orders' ? p.lastYearOrders : p.lastYearRevenue)),
          comparison: true,
        },
      ],
    };
  });

  /** Orders only: the day series carries ciro as one figure, not per channel. */
  protected readonly channelTrendConfig = computed<MultiSeriesConfig>(() => {
    const { points, categories } = this.series();

    return {
      title: this.t('orderTracking.reports.chart.channelTrend'),
      type: 'line',
      categories,
      series: [
        { name: this.t('orderTracking.channel.Web'), data: points.map((p) => p.webOrders) },
        { name: this.t('orderTracking.channel.WhatsApp'), data: points.map((p) => p.whatsAppOrders) },
      ],
    };
  });

  protected readonly channelConfig = computed<SingleSeriesConfig>(() => {
    const current = this.report().current;
    const revenue = this.metric() === 'revenue';

    return {
      title: this.t(`orderTracking.reports.chart.channel.${this.metric()}`),
      type: 'donut',
      data: [
        {
          label: this.t('orderTracking.channel.Web'),
          value: revenue ? current.webRevenue : current.webOrders,
        },
        {
          label: this.t('orderTracking.channel.WhatsApp'),
          value: revenue ? current.whatsAppRevenue : current.whatsAppOrders,
        },
      ],
    };
  });

  private methodLabel(method: string | null): string {
    return method === null
      ? this.t('orderTracking.reports.none')
      : this.t(`orderTracking.payment.${method}`);
  }

  protected readonly paymentConfig = computed<SingleSeriesConfig>(() => {
    const revenue = this.metric() === 'revenue';

    return {
      title: this.t(`orderTracking.reports.chart.payment.${this.metric()}`),
      type: 'donut',
      data: this.report()
        .payments.map((payment) => ({
          label: this.methodLabel(payment.method),
          value: revenue ? payment.revenue : payment.orders,
        }))
        .filter((slice) => slice.value > 0),
    };
  });

  /**
   * Each method's loss among its settled orders, the count beside its name: "Havale (1)" at 100% is one order, not a
   * rate over three hundred. A method with nothing settled yet has no rate and no bar.
   */
  protected readonly lossConfig = computed<SingleSeriesConfig>(() => ({
    title: this.t('orderTracking.reports.chart.loss'),
    type: 'bar',
    horizontal: true,
    data: this.report()
      .payments.filter((payment) => payment.settled > 0)
      .map((payment) => ({
        label: this.t('orderTracking.reports.lossLabel', {
          method: this.methodLabel(payment.method),
          count: payment.settled,
        }),
        value: Math.round(lossRate(payment) ?? 0),
      })),
  }));

  protected readonly hasSettled = computed(() => this.report().payments.some((payment) => payment.settled > 0));
}
