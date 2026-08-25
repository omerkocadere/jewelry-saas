import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import type { ExchangeRateStatusDto, RateItem } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SkeletonModule } from 'primeng/skeleton';
import { Tooltip } from 'primeng/tooltip';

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
    dotClass: 'bg-accent-success',
    borderClass: 'border-surface bg-content',
    valueClass: 'text-color',
  },
  fallback: {
    dotClass: 'bg-accent-primary',
    borderClass: 'border-accent-primary-surface-edge bg-accent-primary-surface',
    valueClass: 'text-accent-primary',
  },
  invalid: {
    dotClass: 'bg-accent-error',
    borderClass: 'border-accent-error-surface-edge bg-accent-error-surface',
    valueClass: 'text-accent-error',
  },
} as const;

/**
 * Compact exchange rate status bar for the product-list page.
 * Shows four rate pills in the tenant's display currency, fetched once per mount — a five-minute
 * auto-refresh was written and then disabled, so the doc no longer promises one.
 * All rates arrive pre-calculated from the backend — no client-side conversion.
 * Pair labels follow market convention: base/quote (e.g. XAU/TRY, USD/TRY, EUR/USD).
 */
@Component({
  selector: 'app-exchange-rate-bar',
  imports: [DatePipe, DecimalPipe, SkeletonModule, Tooltip],
  templateUrl: './exchange-rate-bar.html',
})
export class ExchangeRateBar {
  private readonly client = inject(ExchangeRatesService);
  protected readonly t = injectT();

  private readonly rateResource = rxResource<ExchangeRateStatusDto, void>({
    stream: () => this.client.getExchangeRateStatus(),
  });

  // `hasValue()` and never `value()` outside it: a resource in the error state throws
  // `ResourceValueError` from `value()`, so reading it to *detect* the error crashes the bar
  // instead of rendering the error line.
  readonly loading = computed(() => this.rateResource.isLoading() && !this.rateResource.hasValue());
  readonly hasError = computed(() => this.rateResource.error() !== undefined);
  readonly timestamp = computed(() =>
    this.rateResource.hasValue() ? this.rateResource.value().timestamp : null,
  );

  readonly pills = computed<RatePill[]>(() => {
    if (!this.rateResource.hasValue()) return [];
    const data = this.rateResource.value();
    return [data.gold, data.silver, data.fiat1, data.fiat2].map((item) => this.pill(item));
  });

  private pill(item: RateItem): RatePill {
    let state: keyof typeof PILL_STYLES;
    if (item.price == null) state = 'invalid';
    else if (item.isFallback) state = 'fallback';
    else state = 'healthy';
    return {
      pair: item.pair,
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
    for (const [name, comparison] of [
      ['Harem', item.harem],
      ['Altinkaynak', item.altinkaynak],
    ] as const) {
      const pct = comparison?.deviationPercent;
      if (pct != null)
        lines.push(this.t('rateBar.providerDeviation', { name, pct: pct.toFixed(1) }));
    }
    return lines.length > 0 ? lines.join('\n') : null;
  }
}
