import { formatDate } from '@angular/common';
import { Component, computed, inject, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type {
  GetOrderTrackingReportParams,
  OrderTrackingReportDto,
  ReportPeriod,
} from '@core/api/models';
import { OrderTrackingReportsService } from '@core/api/order-tracking-reports/order-tracking-reports.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { heldValue } from '@core/utils/resource-value';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';
import { LoadError, PageHeader } from '@shared/ui';
import { formatDay, isCompleteRange, parseDay, type DateRange } from '@shared/utils/date-range';
import { labelledOptions } from '@shared/utils/labelled-options';
import { rangeTooLong } from './report-charts';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { Select } from 'primeng/select';
import { SkeletonModule } from 'primeng/skeleton';
import { CancellationsSection } from './cancellations-section';
import { CustomersSection } from './customers-section';
import { NowSection } from './now-section';
import { PeriodSummary } from './period-summary';
import { ProductsSection } from './products-section';
import { RecordsSection } from './records-section';
import { SalesSection } from './sales-section';
import { ShippingSection } from './shipping-section';
import { TimingSection } from './timing-section';

/** The periods the picker offers, in the order a reader looks further back. */
const PERIODS: readonly ReportPeriod[] = [
  'Last7Days',
  'ThisWeek',
  'ThisMonth',
  'Last30Days',
  'Last3Months',
  'ThisYear',
  'Custom',
];

/**
 * Sipariş Takip's report — the owner's: what is in the shop right now, how a period went beside the one before and
 * the same dates a year earlier, and what the orders were made of, when they came and where they went.
 *
 * **One request, one answer.** Every figure comes from the server's `OrderTrackingReportBuilder`, in the shop's
 * days; the page only picks the period and draws. A period change keeps the last report on screen until the next
 * lands (`heldValue`), so the sections stay put under the picker rather than blinking to skeletons.
 */
@Component({
  selector: 'app-order-reports',
  imports: [
    ButtonDirective,
    CancellationsSection,
    CustomersSection,
    DatePicker,
    FormsModule,
    LoadError,
    NowSection,
    PageHeader,
    PeriodSummary,
    ProductsSection,
    RecordsSection,
    SalesSection,
    Select,
    ShippingSection,
    SkeletonModule,
    TimingSection,
  ],
  templateUrl: './order-reports.html',
})
export class OrderReports {
  private readonly api = inject(OrderTrackingReportsService);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();
  protected readonly isMobile = mediaQuerySignal(BREAKPOINT.belowSm);

  protected readonly period = signal<ReportPeriod>('Last30Days');

  /** The two days of a custom period; read only while the period is Custom. */
  protected readonly range = signal<DateRange>(null);

  protected readonly periodOptions = computed(() =>
    labelledOptions(this.t, PERIODS, 'orderTracking.reports.period'),
  );

  protected readonly today = new Date();

  // The failure is shown inline with a retry — suppressed so the reader is not told twice.
  private readonly resource = rxResource<
    OrderTrackingReportDto,
    GetOrderTrackingReportParams | undefined
  >({
    params: () => {
      const period = this.period();
      if (period !== 'Custom') return { period };

      // Nothing is asked until both days are picked: half a range is not a question.
      const range = this.range();
      return isCompleteRange(range) && !rangeTooLong(range[0], range[1])
        ? { period, from: formatDay(range[0]), to: formatDay(range[1]) }
        : undefined;
    },
    stream: ({ params }) => this.api.getOrderTrackingReport(params, suppressErrors()),
  });

  protected readonly report = heldValue(this.resource);

  /** A picked range the server would refuse, said under the picker instead of a failed request. */
  protected readonly tooLong = computed(() => {
    const range = this.range();
    return this.period() === 'Custom' && isCompleteRange(range) && rangeTooLong(range[0], range[1]);
  });
  protected readonly hasError = computed(() => this.resource.status() === 'error');
  protected readonly isLoading = computed(() => this.resource.isLoading());

  /** The first stored order's day — the panel holds nothing before it, so a long period starts there. */
  protected readonly firstDay = computed(() => {
    const day = this.report()?.firstOrderDay;
    return day ? formatDate(parseDay(day), 'd MMMM yyyy', this.locale) : null;
  });

  protected refresh(): void {
    this.resource.reload();
  }
}
