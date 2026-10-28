import { CurrencyPipe, DecimalPipe, PercentPipe } from '@angular/common';
import { Component, computed, input, signal } from '@angular/core';
import type { OrderTrackingReportDto, ReportShareDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';
import { ChartCard, EmptyState, type SingleSeriesConfig } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { TableModule } from 'primeng/table';
import { foldTop, share } from './report-charts';

/** How many bars and rows show before "Tümünü göster" — a phone's screen of them. */
const TOP = 10;

/** What the period's pieces were: kinds, groups, stock or drawing, plating — and the products that sold most. */
@Component({
  selector: 'app-report-products',
  imports: [ButtonDirective, ChartCard, CurrencyPipe, DecimalPipe, EmptyState, PercentPipe, TableModule],
  templateUrl: './products-section.html',
})
export class ProductsSection {
  readonly report = input.required<OrderTrackingReportDto>();
  protected readonly t = injectT();

  protected readonly isMobile = mediaQuerySignal(BREAKPOINT.belowSm);

  protected readonly showAll = signal(false);

  protected readonly hasPieces = computed(() => this.report().current.pieces > 0);

  private slices(rows: readonly ReportShareDto[], label: (name: string) => string): { label: string; value: number }[] {
    return rows.map((row) => ({
      label: row.name === null ? this.t('orderTracking.reports.none') : label(row.name),
      value: row.pieces,
    }));
  }

  protected readonly kindsConfig = computed<SingleSeriesConfig>(() => ({
    title: this.t('orderTracking.reports.chart.kinds'),
    type: 'donut',
    data: this.slices(this.report().kinds, (name) => name),
  }));

  protected readonly fulfilmentConfig = computed<SingleSeriesConfig>(() => ({
    title: this.t('orderTracking.reports.chart.fulfilment'),
    type: 'donut',
    data: this.slices(this.report().fulfilment, (name) => this.t(`orderTracking.fulfilment.${name}`)),
  }));

  /**
   * Only the platings written on a piece: most web pieces carry none (Eli Star, October 2026: 920 of 1.021), and a
   * donut that is nine tenths "Belirtilmemiş" says nothing about the platings. The unwritten ones are counted under it.
   */
  protected readonly platingConfig = computed<SingleSeriesConfig>(() => ({
    title: this.t('orderTracking.reports.chart.plating'),
    type: 'donut',
    data: foldTop(
      this.slices(
        this.report().plating.filter((row) => row.name !== null),
        (name) => name,
      ),
      6,
      this.t('orderTracking.reports.other'),
    ),
  }));

  protected readonly unplated = computed(
    () => this.report().plating.find((row) => row.name === null)?.pieces ?? 0,
  );

  protected readonly hasPlating = computed(() => this.report().plating.some((row) => row.name !== null));

  protected readonly groupsConfig = computed<SingleSeriesConfig>(() => ({
    title: this.t('orderTracking.reports.chart.groups'),
    type: 'bar',
    horizontal: true,
    data: foldTop(
      this.slices(this.report().groups, (name) => name),
      TOP,
      this.t('orderTracking.reports.other'),
    ),
  }));

  protected readonly products = computed(() => {
    const pieces = this.report().current.pieces;
    return this.report().products.map((product) => ({
      ...product,
      share: share(product.pieces, pieces),
    }));
  });

  protected readonly shownProducts = computed(() =>
    this.showAll() ? this.products() : this.products().slice(0, TOP),
  );

  protected readonly top = TOP;
}
