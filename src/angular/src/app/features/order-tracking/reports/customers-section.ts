import { CurrencyPipe, DecimalPipe, PercentPipe } from '@angular/common';
import { Component, computed, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { OrderTrackingReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ChartCard, EmptyState, type SingleSeriesConfig } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { TableModule } from 'primeng/table';
import { share } from './report-charts';

const TOP = 10;

/**
 * Who ordered and from where: the provinces, first orders against returning customers, and the customers with the
 * most orders — each name a link to their orders in the list, either channel.
 */
@Component({
  selector: 'app-report-customers',
  imports: [
    ButtonDirective,
    ChartCard,
    CurrencyPipe,
    DecimalPipe,
    EmptyState,
    PercentPipe,
    RouterLink,
    TableModule,
  ],
  templateUrl: './customers-section.html',
})
export class CustomersSection {
  readonly report = input.required<OrderTrackingReportDto>();
  protected readonly t = injectT();

  protected readonly showAllCities = signal(false);

  protected readonly hasOrders = computed(() => this.report().current.orders > 0);

  protected readonly citiesConfig = computed<SingleSeriesConfig>(() => ({
    title: this.t('orderTracking.reports.chart.cities'),
    type: 'bar',
    horizontal: true,
    // The ten, without the rest summed into one bar: "Diğer" outweighed İstanbul and drew the eye from the
    // provinces it was there to rank. All of them are a tap away in the table under it.
    data: this.report()
      .cities.slice(0, TOP)
      .map((city) => ({ label: city.city || this.t('orderTracking.reports.none'), value: city.orders })),
  }));

  protected readonly cities = computed(() => {
    const orders = this.report().current.orders;
    return this.report().cities.map((city) => ({ ...city, share: share(city.orders, orders) }));
  });

  protected readonly newReturningConfig = computed<SingleSeriesConfig>(() => {
    const customers = this.report().customers;
    return {
      title: this.t('orderTracking.reports.chart.newReturning'),
      type: 'donut',
      data: [
        { label: this.t('orderTracking.reports.customers.new'), value: customers.newOrders },
        { label: this.t('orderTracking.reports.customers.returning'), value: customers.returningOrders },
      ],
    };
  });
}
