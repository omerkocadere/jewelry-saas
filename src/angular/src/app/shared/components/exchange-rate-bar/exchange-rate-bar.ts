import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ExchangeRateStatusDto, ExchangeRatesClient, RateItem } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state/session.store';
import { SkeletonModule } from 'primeng/skeleton';
import { TooltipModule } from 'primeng/tooltip';

interface RatePill {
  code: string;
  label: string;
  price: number | undefined;
  unit: string;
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
 * Shows four rate pills based on the tenant's PreferredCurrency. Auto-refreshes every 5 min.
 * Providers supply only TRY-based pairs; USD/EUR rates are derived on the fly.
 */
@Component({
  selector: 'app-exchange-rate-bar',
  imports: [DatePipe, DecimalPipe, SkeletonModule, TooltipModule],
  templateUrl: './exchange-rate-bar.html',
})
export class ExchangeRateBarComponent {
  private readonly client = inject(ExchangeRatesClient);
  private readonly session = inject(SessionStore);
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

    const { goldTry, silverTry, usdTry, eurTry } = data;
    const currency = this.session.tenantCurrency();

    if (currency === 'USD') {
      return [
        this.pill('XAU', this.t('rateBar.gold'), this.divide(goldTry, usdTry), 'g/$'),
        this.pill('XAG', this.t('rateBar.silver'), this.divide(silverTry, usdTry), 'g/$'),
        this.pill('TRY', this.t('rateBar.try'), this.invertRate(usdTry), '₺/$'),
        this.pill('EUR', this.t('rateBar.eur'), this.divide(eurTry, usdTry), '€/$'),
      ];
    }

    if (currency === 'EUR') {
      return [
        this.pill('XAU', this.t('rateBar.gold'), this.divide(goldTry, eurTry), 'g/€'),
        this.pill('XAG', this.t('rateBar.silver'), this.divide(silverTry, eurTry), 'g/€'),
        this.pill('TRY', this.t('rateBar.try'), this.invertRate(eurTry), '₺/€'),
        this.pill('USD', this.t('rateBar.usd'), this.divide(usdTry, eurTry), '$/€'),
      ];
    }

    return [
      this.pill('XAU', this.t('rateBar.gold'), goldTry, 'g/₺'),
      this.pill('XAG', this.t('rateBar.silver'), silverTry, 'g/₺'),
      this.pill('USD', this.t('rateBar.usd'), usdTry, '$/₺'),
      this.pill('EUR', this.t('rateBar.eur'), eurTry, '€/₺'),
    ];
  });

  // "1 X = N TRY" → "1 TRY = 1/N X". Spreads source as-is; backend already masks provider
  // info and deviation per caller role — no need to strip anything here.
  private invertRate(source: RateItem): RateItem {
    const valid = source.price != null && source.price !== 0;
    return {
      ...source,
      isFallback: valid && source.isFallback,
      price: valid ? 1 / source.price! : undefined,
    };
  }

  // Derives a cross-rate (a ÷ b) — e.g. Gold/USD = GoldTRY ÷ USDTRY.
  // No provider publishes this pair; propagates fallback provider from the fallback constituent.
  private divide(a: RateItem, b: RateItem): RateItem {
    const valid = a.price != null && b.price != null && b.price !== 0;
    const isFallback = valid && (a.isFallback || b.isFallback);
    const fallbackProvider = a.isFallback ? a.provider : b.provider;
    return {
      isFallback,
      price: valid ? a.price! / b.price! : undefined,
      rejectionReason: a.rejectionReason ?? b.rejectionReason,
      provider: isFallback ? fallbackProvider : null,
      harem: { status: 'Missing' as const },
      altinkaynak: { status: 'Missing' as const },
    };
  }

  private pill(code: string, label: string, item: RateItem, unit: string): RatePill {
    let state: keyof typeof PILL_STYLES;
    if (item.price == null) {
      state = 'invalid';
    } else {
      state = item.isFallback ? 'fallback' : 'healthy';
    }
    return {
      code,
      label,
      unit,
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
