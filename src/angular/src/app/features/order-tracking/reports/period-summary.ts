import { formatCurrency, formatDate, formatNumber, formatPercent } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { OrderTrackingReportDto, ReportFiguresDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';
import { DeltaBadge, Explain, deltaReading, type DeltaReading } from '@shared/ui';
import { parseDay } from '@shared/utils/date-range';
import { TableModule } from 'primeng/table';
import { averageBasket, change, comparable, comparesWhileRunning, share } from './report-charts';

type Kind = 'count' | 'money' | 'percent' | 'days';

interface Line {
  key: string;
  kind: Kind;
  /** Cancellations, returns, days to the carrier: a rise is the bad news. */
  lowerIsBetter?: boolean;
  /** A count or a sum, which only grows while the period runs — see `toneOf`. A ratio is not. */
  accumulates?: boolean;
  /** A help popover beside the label. */
  help?: string;
  of: (figures: ReportFiguresDto) => number | null;
}

/** The rows, top to bottom — what the period brought, then what it lost, then how fast it went. */
const LINES: readonly Line[] = [
  { key: 'orders', kind: 'count', accumulates: true, of: (f) => f.orders },
  { key: 'pieces', kind: 'count', accumulates: true, of: (f) => f.pieces },
  {
    key: 'revenue',
    kind: 'money',
    accumulates: true,
    help: 'orderTracking.reports.help.revenue',
    of: (f) => f.revenue,
  },
  { key: 'basket', kind: 'money', of: averageBasket },
  { key: 'whatsAppShare', kind: 'percent', of: (f) => share(f.whatsAppOrders, f.orders) },
  { key: 'cancelled', kind: 'count', accumulates: true, lowerIsBetter: true, of: (f) => f.cancelled },
  { key: 'cancelRate', kind: 'percent', of: (f) => share(f.cancelled, f.placed) },
  { key: 'returned', kind: 'count', accumulates: true, lowerIsBetter: true, of: (f) => f.returned },
  { key: 'returnRate', kind: 'percent', of: (f) => share(f.returned, f.placed) },
  { key: 'resends', kind: 'count', accumulates: true, of: (f) => f.resends },
  { key: 'repairs', kind: 'count', accumulates: true, of: (f) => f.repairs },
  { key: 'shipDays', kind: 'days', lowerIsBetter: true, of: (f) => f.averageShipDays },
];

interface Cell {
  text: string;
  /** Against this period's figure; none for this period itself, or against nothing. */
  delta: DeltaReading | null;
}

/**
 * The period's figures beside the period before it and the same dates a year earlier — the counter's period table,
 * for orders. A change is coloured as `DASHBOARD-THRESHOLDS.md` #15 says, inverted where less is better.
 */
@Component({
  selector: 'app-report-period-summary',
  imports: [DeltaBadge, Explain, TableModule],
  templateUrl: './period-summary.html',
})
export class PeriodSummary {
  readonly report = input.required<OrderTrackingReportDto>();
  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);
  protected readonly isMobile = mediaQuerySignal(BREAKPOINT.belowSm);

  /** The three windows' dates, for the column heads — as the server counted them. */
  protected readonly windows = computed(() => {
    const report = this.report();
    const span = (from: string, to: string) =>
      `${formatDate(parseDay(from), 'd MMM yyyy', this.locale)} – ${formatDate(parseDay(to), 'd MMM yyyy', this.locale)}`;

    return {
      current: span(report.from, report.to),
      previous: span(report.previousWindow.from, report.previousWindow.to),
      lastYear: span(report.lastYearWindow.from, report.lastYearWindow.to),
    };
  });

  /** Which comparison windows the stored history covers whole — only they get a change. */
  protected readonly covered = computed(() => {
    const report = this.report();
    return {
      previous: comparable(report.firstOrderDay, report.previousWindow.from),
      lastYear: comparable(report.firstOrderDay, report.lastYearWindow.from),
    };
  });

  protected readonly rows = computed(() => {
    const report = this.report();
    const running = comparesWhileRunning(report.days.length, report.to === report.today);
    const covered = this.covered();

    return LINES.map((line) => {
      const current = line.of(report.current);
      const cell = (value: number | null, compared: boolean): Cell => {
        // A share moves in points, not percent: 20% → 25% is not "+25%". Its figures stand without a badge.
        const moved =
          compared && line.kind !== 'percent' && current !== null && value !== null
            ? change(current, value)
            : null;
        return {
          text: this.format(value, line.kind),
          delta:
            moved === null
              ? null
              : deltaReading(moved, running && !!line.accumulates, this.locale, line.lowerIsBetter),
        };
      };

      return {
        key: line.key,
        help: line.help,
        label: this.t(`orderTracking.reports.row.${line.key}`),
        current: cell(current, false),
        previous: cell(line.of(report.previous), covered.previous),
        lastYear: cell(line.of(report.lastYear), covered.lastYear),
      };
    });
  });

  private format(value: number | null, kind: Kind): string {
    if (value === null) return '—';

    switch (kind) {
      case 'money':
        // Whole lira, as every amount on this page: kuruş on a period's turnover is noise.
        return formatCurrency(value, this.locale, '₺', 'TRY', '1.0-0');
      case 'percent':
        return formatPercent(value / 100, this.locale, '1.0-0');
      case 'days':
        return this.t('orderTracking.reports.days', { days: formatNumber(value, this.locale, '1.0-1') });
      default:
        return formatNumber(value, this.locale, '1.0-0');
    }
  }
}
