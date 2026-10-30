import { formatDate } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { OrderTrackingReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ChartCard, EmptyState, type HeatmapConfig } from '@shared/ui';
import { parseDay } from '@shared/utils/date-range';
import { SelectButton } from 'primeng/selectbutton';
import { calendarWeeks, dayNumber, hourGrid, isoDay, type HourChannel } from './report-charts';

/** A Monday, for naming the weekday rows in the reader's language. */
const REFERENCE_MONDAY = dayNumber('2026-08-10');

/**
 * When orders come: the hour and weekday of the period's orders — the web shop's customers, the WhatsApp entries, or
 * both — and a year of days as a calendar.
 */
@Component({
  selector: 'app-report-timing',
  imports: [ChartCard, EmptyState, FormsModule, SelectButton],
  templateUrl: './timing-section.html',
})
export class TimingSection {
  readonly report = input.required<OrderTrackingReportDto>();
  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);

  protected readonly channel = signal<HourChannel>('all');

  protected readonly channelOptions = computed(() => [
    { value: 'all' as const, label: this.t('orderTracking.reports.channelAll') },
    { value: 'Web' as const, label: this.t('orderTracking.channel.Web') },
    { value: 'WhatsApp' as const, label: this.t('orderTracking.channel.WhatsApp') },
  ]);

  private readonly weekdayNames = computed(() =>
    Array.from({ length: 7 }, (_, weekday) =>
      formatDate(parseDay(isoDay(REFERENCE_MONDAY + weekday)), 'EEEEEE', this.locale),
    ),
  );

  /** Orders in the chosen channel — WhatsApp picked in a tenant with none draws a sentence, not an empty grid. */
  protected readonly hasHours = computed(() =>
    this.report().hours.some((cell) => this.channel() === 'all' || cell.channel === this.channel()),
  );

  protected readonly hasCalendar = computed(() => this.report().calendar.length > 0);

  /**
   * Seven weekday rows of twenty-four hours. Rows reversed because ApexCharts stacks the first series at the
   * bottom: Sunday first puts Monday on top, the order a week is read in.
   */
  protected readonly hoursConfig = computed<HeatmapConfig>(() => {
    const grid = hourGrid(this.report().hours, this.channel());
    const names = this.weekdayNames();
    const hour = (h: number) => `${String(h).padStart(2, '0')}:00`;

    return {
      title: this.t('orderTracking.reports.chart.hours'),
      type: 'heatmap',
      unit: this.t('orderTracking.reports.ordersUnit'),
      help: this.t('orderTracking.reports.hoursHelp'),
      emptyLabel: this.t('orderTracking.reports.noOrders'),
      // Fits a phone's card whole: a day has no "latest end" to park a scrolled grid at, and scrolled, the weekday
      // names at its left edge went off screen with the early hours.
      minPointWidth: 10,
      // Seven rows tall enough to name each: at the default height ApexCharts dropped three weekday names.
      tall: true,
      // Every third hour named: 24 labels on a phone run into each other.
      xLabel: (x) => (Number(x.slice(0, 2)) % 3 === 0 ? x : ''),
      series: grid
        .map((row, weekday) => ({
          name: names[weekday],
          data: row.map((orders, h) => ({
            x: hour(h),
            y: orders,
            label: `${names[weekday]} ${hour(h)}`,
          })),
        }))
        .reverse(),
    };
  });

  /** A year of days as 52 week columns of seven, the counter's sales calendar for orders. */
  protected readonly calendarConfig = computed<HeatmapConfig>(() => {
    const report = this.report();
    const grid = calendarWeeks(report.calendar, report.today);
    const names = this.weekdayNames();
    // One month name per month, on the column holding that month's first day.
    const ticks = new Map(
      grid.weekStarts.map((start) => {
        const monday = dayNumber(start);
        const first = Array.from({ length: 7 }, (_, i) => isoDay(monday + i)).find((day) =>
          day.endsWith('-01'),
        );
        return [start, first ? formatDate(parseDay(first), 'MMM', this.locale) : ''];
      }),
    );

    return {
      title: this.t('orderTracking.reports.chart.calendar'),
      type: 'heatmap',
      unit: this.t('orderTracking.reports.ordersUnit'),
      help: this.t('orderTracking.reports.calendarHelp'),
      emptyLabel: this.t('orderTracking.reports.noOrders'),
      // 13px a week, as the counter's calendar: on a phone the year swipes rather than shrinking to a smear.
      minPointWidth: 13,
      xLabel: (x) => ticks.get(x) ?? '',
      series: grid.rows
        .map((row, weekday) => ({
          name: names[weekday],
          data: row.map((orders, week) => ({
            x: grid.weekStarts[week],
            y: orders,
            label: formatDate(
              parseDay(isoDay(dayNumber(grid.weekStarts[week]) + weekday)),
              'd MMMM yyyy, EEEE',
              this.locale,
            ),
          })),
        }))
        .reverse(),
    };
  });
}
