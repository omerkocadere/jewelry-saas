import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ExchangeRateStatusDto, ExchangeRatesClient, RateItem } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { SkeletonModule } from 'primeng/skeleton';
import { TooltipModule } from 'primeng/tooltip';

interface RatePill {
  pair: string;
  price: number | undefined;
  tooltip: string | null;
  dotClass: string;
  borderClass: string;
  valueClass: string;
}

const PILL_STYLES = {
  healthy: {
    dotClass: 'bg-emerald-500',
    borderClass: 'border-surface-200 bg-white',
    valueClass: 'text-surface-800',
  },
  fallback: {
    dotClass: 'bg-amber-500',
    borderClass: 'border-amber-200 bg-amber-50/50',
    valueClass: 'text-amber-700',
  },
  invalid: {
    dotClass: 'bg-red-500',
    borderClass: 'border-red-200 bg-red-50/50',
    valueClass: 'text-red-600',
  },
} as const;

/**
 * Compact exchange rate status bar for the product-list page.
 * Shows four rate pills in the tenant's display currency. Auto-refreshes every 5 min.
 * All rates arrive pre-calculated from the backend — no client-side conversion.
 * Pair labels follow market convention: base/quote (e.g. XAU/TRY, USD/TRY, EUR/USD).
 */
@Component({
  selector: 'app-exchange-rate-bar',
  imports: [DatePipe, DecimalPipe, SkeletonModule, TooltipModule],
  templateUrl: './exchange-rate-bar.html',
})
export class ExchangeRateBarComponent {
  private readonly client = inject(ExchangeRatesClient);
  protected readonly t = injectT();

  private readonly rateResource = rxResource<ExchangeRateStatusDto, void>({
    stream: () => this.client.getExchangeRateStatus(),
  });

  // constructor() {
  //   interval(5 * 60 * 1000)
  //     .pipe(takeUntilDestroyed())
  //     .subscribe(() => this.rateResource.reload());
  // }

  readonly loading = computed(() => this.rateResource.isLoading() && !this.rateResource.value());
  readonly hasError = computed(() => !!this.rateResource.error() && !this.rateResource.value());
  readonly timestamp = computed(() =>
    this.rateResource.hasValue() ? this.rateResource.value().timestamp : null,
  );

  readonly pills = computed<RatePill[]>(() => {
    const data = this.rateResource.value();
    if (!data) return [];

    return [data.gold, data.silver, data.fiat1, data.fiat2]
      .map(item => this.pill(item.pair, item));
  });

  private pill(pair: string, item: RateItem): RatePill {
    let state: keyof typeof PILL_STYLES;
    if (item.price == null) state = 'invalid';
    else if (item.isFallback) state = 'fallback';
    else state = 'healthy';
    return {
      pair,
      price: item.price ?? undefined,
      tooltip: this.buildTooltip(item),
      ...PILL_STYLES[state],
    };
  }

  private buildTooltip(item: RateItem): string | null {
    const lines: string[] = [];
    if (item.price == null) {
      lines.push(this.t('rateBar.unavailable'));
      if (item.rejectionReason) lines.push(item.rejectionReason);
    } else if (item.isFallback) {
      lines.push(this.t('rateBar.fallbackSource', { name: item.provider ?? '?' }));
    } else if (item.provider) {
      lines.push(this.t('rateBar.provider', { name: item.provider }));
    }
    if (item.harem?.deviationPercent != null)
      lines.push(
        this.t('rateBar.providerDeviation', {
          name: 'Harem',
          pct: item.harem.deviationPercent.toFixed(1),
        }),
      );
    if (item.altinkaynak?.deviationPercent != null)
      lines.push(
        this.t('rateBar.providerDeviation', {
          name: 'Altinkaynak',
          pct: item.altinkaynak.deviationPercent.toFixed(1),
        }),
      );
    return lines.length > 0 ? lines.join('\n') : null;
  }
}
