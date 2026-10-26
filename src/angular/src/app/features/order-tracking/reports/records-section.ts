import { formatCurrency, formatDate, formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { OrderTrackingReportDto, ReportRecordDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { EmptyState } from '@shared/ui';
import { parseDay } from '@shared/utils/date-range';
import { CardModule } from 'primeng/card';

/**
 * The best day, week and month of the stored history — by orders and by ciro — each with the figure it won by and
 * when. A week carries its Monday, said as a week, or "8 Haz 2026" under "En iyi hafta" reads as a day.
 */
@Component({
  selector: 'app-report-records',
  imports: [CardModule, EmptyState],
  templateUrl: './records-section.html',
})
export class RecordsSection {
  readonly report = input.required<OrderTrackingReportDto>();
  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);

  protected readonly records = computed(() => {
    const records = this.report().records;
    const when = (record: ReportRecordDto, span: 'day' | 'week' | 'month') => {
      const start = parseDay(record.start);
      switch (span) {
        case 'day':
          return formatDate(start, 'd MMMM yyyy', this.locale);
        case 'week':
          return this.t('orderTracking.reports.weekOf', {
            date: formatDate(start, 'd MMM yyyy', this.locale),
          });
        default:
          return formatDate(start, 'MMMM yyyy', this.locale);
      }
    };
    const entry = (key: string, span: 'day' | 'week' | 'month', record: ReportRecordDto | null, money: boolean) =>
      record
        ? {
            label: this.t(key),
            value: money
              ? formatCurrency(record.value, this.locale, '₺', 'TRY', '1.0-0')
              : this.t('orderTracking.reports.ordersCount', {
                  count: formatNumber(record.value, this.locale, '1.0-0'),
                }),
            when: when(record, span),
          }
        : null;

    return [
      entry('orderTracking.reports.records.dayByOrders', 'day', records.dayByOrders, false),
      entry('orderTracking.reports.records.weekByOrders', 'week', records.weekByOrders, false),
      entry('orderTracking.reports.records.monthByOrders', 'month', records.monthByOrders, false),
      entry('orderTracking.reports.records.dayByRevenue', 'day', records.dayByRevenue, true),
      entry('orderTracking.reports.records.weekByRevenue', 'week', records.weekByRevenue, true),
      entry('orderTracking.reports.records.monthByRevenue', 'month', records.monthByRevenue, true),
    ].filter((record) => record !== null);
  });
}
