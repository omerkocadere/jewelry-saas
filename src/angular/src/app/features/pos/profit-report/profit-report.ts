import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import type { GetProfitReportParams } from '@core/api/models';
import { ReportsService } from '@core/api/reports/reports.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { FineGramPipe } from '@shared/money';
import { LoadError, PageHeader, StatCard } from '@shared/ui';
import { formatDay } from '@shared/utils/date-range';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { ProfitRankList } from './profit-rank-list/profit-rank-list';
import { rangeOf, type ProfitPeriod } from './profit-period';

/**
 * What the shop actually earned, in fine gold — the question a price list cannot answer.
 *
 * <p><b>Has, not lira.</b> A jeweler's position is metal and lira is only what it cost that morning;
 * a month measured in lira flatters itself every time gold moves. Grams are also one unit across
 * every currency a fiş may be written in, so a shop selling in lira and dollars gets one honest
 * total rather than two that cannot be added.</p>
 *
 * <p><b>Two sources of profit, kept apart.</b> What was sold, and what was taken in — a hurda bought
 * under the shop's own milyem earns real money without any piece leaving the shelf. Adding them into
 * one figure would let a good month of buying hide a month of discounting, which is why the shortfall
 * against the price list is measured on the sale side alone.</p>
 *
 * <p>Its own screen rather than a panel on the dashboard: the dashboard's cold-load budget is
 * already spent, and a shop owner looking for takings goes to `/sales`, where this now sits beside
 * the summary.</p>
 */
@Component({
  selector: 'app-profit-report',
  imports: [
    DatePicker,
    DatePipe,
    FineGramPipe,
    FloatLabel,
    LoadError,
    Message,
    PageHeader,
    ProfitRankList,
    Select,
    SelectButton,
    SIGNAL_FORM,
    Skeleton,
    StatCard,
  ],
  templateUrl: './profit-report.html',
})
export class ProfitReport {
  private readonly api = inject(ReportsService);
  private readonly lookup = inject(LookupData);
  protected readonly t = injectT();

  // A factory, not a constant: `clear` hands its result straight to the model, and a shared object
  // would let one visit's dates alias the next one's.
  private static defaults() {
    return {
      period: 'today' as ProfitPeriod,
      storeId: null as number | null,
      from: new Date(),
      to: new Date(),
    };
  }

  private readonly criteria = signal(ProfitReport.defaults());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.criteria);

  protected readonly periods = computed(() =>
    (['today', 'week', 'month', 'custom'] as const).map((value) => ({
      value,
      label: this.t(`reports.profit.period.${value}`),
    })),
  );

  protected readonly storeOptions = computed(() =>
    this.lookup.stores().map((s) => ({ value: s.id, label: s.name })),
  );

  /** Store names for the ranking, which travels as ids so a renamed branch reads correctly. */
  private readonly storeNames = computed(
    () => new Map(this.lookup.stores().map((s) => [s.id, s.name])),
  );

  /**
   * The window the presets resolve to.
   *
   * <p>Read from the criteria so a single signal drives the request: the picker writes `period`, the
   * datepickers write `from`/`to`, and both land in the same model rather than a preset and a range
   * that can disagree about which one the query should believe.</p>
   */
  protected readonly range = computed(() => {
    const c = this.criteria();

    return rangeOf(c.period, new Date(), { from: c.from, to: c.to });
  });

  protected readonly isCustom = computed(() => this.criteria().period === 'custom');

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice.
  private readonly resource = rxResource({
    params: () => ({ ...this.range(), storeId: this.criteria().storeId }),
    stream: ({ params }) =>
      this.api.getProfitReport(
        {
          From: formatDay(params.from),
          To: formatDay(params.to),
          StoreId: params.storeId ?? undefined,
        } satisfies GetProfitReportParams,
        suppressErrors(),
      ),
  });

  protected readonly report = valueOr(this.resource, null);
  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected reload(): void {
    this.resource.reload();
  }

  protected readonly totals = computed(() => this.report()?.totals ?? null);
  protected readonly byProduct = computed(() => this.report()?.byProduct ?? []);
  protected readonly bySeller = computed(() => this.report()?.bySeller ?? []);
  protected readonly byStore = computed(() => this.report()?.byStore ?? []);
  protected readonly stores = computed(() => this.storeNames());

  /**
   * The best day of the period, so the daily series says something without a chart.
   *
   * <p>A chart was the obvious answer and is the wrong one here: a shop owner asking "kaç has
   * kazandık" wants the total and the one day that stands out, and a sparkline of eleven bars on a
   * 375 px screen is decoration. If a trend is asked for later it belongs in `app-chart-card`.</p>
   */
  protected readonly bestDay = computed(() => {
    const days = this.report()?.daily ?? [];
    if (days.length === 0) return null;

    return days.reduce((best, day) => (day.totalProfit > best.totalProfit ? day : best));
  });

  /** Days with any activity — the denominator the reader assumes when they see a best day. */
  protected readonly dayCount = computed(() => this.report()?.daily.length ?? 0);
}
