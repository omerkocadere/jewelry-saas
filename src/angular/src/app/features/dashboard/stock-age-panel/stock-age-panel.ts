import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import type { StaleProductDto, StockAgeBucketDto } from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { FineGramPipe } from '@shared/money';
import { CardHeader } from '@shared/ui';
import { CardModule } from 'primeng/card';
import { MeterGroupModule } from 'primeng/metergroup';
import { TableModule } from 'primeng/table';

/**
 * One CSS variable per band, oldest last. These are the app's own accent tokens rather than literal
 * colours, so the ramp follows the theme into dark mode without a second definition.
 *
 * A status palette is the right family here and not a decorative one: shelf age has a direction —
 * fresh is good, six months is not — and the design system reserves these six names for exactly that
 * kind of meaning. Every band also carries a written label, so the colour is never the only cue.
 */
const BAND_COLORS = [
  'var(--p-app-accent-success)',
  'var(--p-app-accent-info)',
  'var(--p-app-accent-warn)',
  'var(--p-app-accent-error)',
];

/**
 * How long the stock has been sitting, and which pieces have sat longest.
 *
 * `Product.Created` had never been read anywhere in the app before this panel. It costs no schema
 * change and answers the question a jeweler cannot answer from a stock count alone: not *how much*
 * is in the case, but *how long it has been there*.
 */
@Component({
  selector: 'app-stock-age-panel',
  imports: [
    CardModule,
    CardHeader,
    MeterGroupModule,
    TableModule,
    DecimalPipe,
    FineGramPipe,
    ProductDetail,
  ],
  templateUrl: './stock-age-panel.html',
})
export class StockAgePanel {
  readonly buckets = input.required<StockAgeBucketDto[]>();
  readonly oldest = input.required<StaleProductDto[]>();

  /** The meter's ceiling. Bands are a share of all active stock, not of each other. */
  readonly totalProducts = input.required<number>();

  private readonly lookup = inject(LookupData);
  protected readonly t = injectT();

  // ── Detail drawer ────────────────────────────────────────────
  protected readonly selectedProductId = signal<number | null>(null);
  protected readonly detailDrawerVisible = signal(false);

  protected openDetail(id: number): void {
    this.selectedProductId.set(id);
    this.detailDrawerVisible.set(true);
  }

  /**
   * The bands, labelled once. The meter and the gram breakdown below it both read from here so a
   * band can never be named two different ways on the same card.
   *
   * Index-aligned with the response, which the server guarantees is always four bands, oldest last.
   */
  protected readonly bands = computed(() =>
    this.buckets().map((bucket, index) => ({
      label: this.bandLabel(bucket),
      productCount: bucket.productCount,
      fineCostGoldGrams: bucket.fineCostGoldGrams,
      // Undefined past the palette rather than reusing the last stop: a fifth band drawn in the
      // same red as the fourth would read as one band, which is worse than PrimeNG's own default.
      color: BAND_COLORS.at(index),
    })),
  );

  /** `MeterItem[]` as PrimeNG defines it: label, value, colour. */
  protected readonly meterItems = computed(() =>
    this.bands().map(({ label, productCount, color }) => ({ label, value: productCount, color })),
  );

  /** Empty until something is in stock — a meter of four zeroes says nothing. */
  protected readonly hasStock = computed(() => this.totalProducts() > 0);

  protected readonly rows = computed(() =>
    this.oldest().map((product) => ({
      ...product,
      // Days are computed here, not on the server: the report is cached for half an hour, and an
      // age baked in at cache-write time would be the one number on the page that drifts.
      days: Math.max(0, Math.floor((Date.now() - Date.parse(product.created)) / 86_400_000)),
      categoryName: this.lookup.getCategoryById(product.categoryId)?.name ?? product.categoryCode,
    })),
  );

  /** The open-ended band reads "181+ days"; the others read as a range. */
  private bandLabel(bucket: StockAgeBucketDto): string {
    return bucket.toDays === null || bucket.toDays === undefined
      ? this.t('reports.ageBandOpen', { from: bucket.fromDays })
      : this.t('reports.ageBand', { from: bucket.fromDays, to: bucket.toDays });
  }
}
