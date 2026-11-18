import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import type { ExchangeRateStatusDto, RateItem } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { UNIT_PRICE_DECIMALS } from '@shared/money';
import { Popover } from 'primeng/popover';
import { SkeletonModule } from 'primeng/skeleton';

interface RatePill {
  pair: string;
  price: number | undefined;
  /** Why this reads the way it does — one line each, rendered in the pill's popover. */
  detail: string[];
  /** What a screen reader announces for the pill's button. */
  label: string;
  dotClass: string;
  borderClass: string;
  valueClass: string;
}

const PILL_STYLES = {
  healthy: {
    dotClass: 'bg-accent-success',
    borderClass: 'border-transparent bg-content',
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
 *
 * Shows one pill per watched instrument in the tenant's display currency, fetched once per mount —
 * a five-minute auto-refresh was written and then disabled, so the doc no longer promises one.
 * All rates arrive pre-calculated from the backend; pair labels follow market convention
 * (base/quote, e.g. HAS/TRY, USD/TRY, EUR/USD).
 *
 * **Tap, not hover.** Which feed served a price, how far it has drifted, and why a pill shows no
 * price at all used to live in a `pTooltip`. There is no hover on a phone, and this bar exists for a
 * jeweler standing at the counter holding one — so the whole explanation was unreachable on the only
 * device that matters here. Each pill is now a button opening a popover, which works the same under
 * a finger, a mouse and a keyboard.
 */
@Component({
  selector: 'app-exchange-rate-bar',
  imports: [DatePipe, DecimalPipe, SkeletonModule, Popover],
  templateUrl: './exchange-rate-bar.html',
})
export class ExchangeRateBar {
  private readonly client = inject(ExchangeRatesService);
  protected readonly t = injectT();

  /**
   * Every pill is a rate — a gram of has or silver, a note, EUR/USD — never a has figure, so it is
   * printed as a rate: two places at least, up to the four a rate is held to (`(18,4)`). Two at most
   * left a USD tenant reading EUR/USD 1.08 and XAG/USD 1.20, about a cent's resolution on a figure the
   * counter prints to four.
   */
  protected readonly rateDigits = `1.2-${UNIT_PRICE_DECIMALS}`;

  // Toast suppressed: the bar says the failure in its own line, and without it one failure would be
  // reported twice.
  private readonly rateResource = rxResource<ExchangeRateStatusDto, void>({
    stream: () => this.client.getExchangeRateStatus(suppressErrors()),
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

    const detail = this.buildDetail(item);

    return {
      pair: item.pair,
      price: item.price ?? undefined,
      detail,
      // The pair alone would announce as "HAS/TRY", which says nothing about what the button does.
      label: [item.pair, ...detail].join('. '),
      ...PILL_STYLES[state],
    };
  }

  private buildDetail(item: RateItem): string[] {
    const lines: string[] = [];

    if (item.price == null) {
      lines.push(this.t('rateBar.unavailable'));
      if (item.rejectionReason) lines.push(item.rejectionReason);
    } else if (item.isFallback) {
      lines.push(
        this.t('rateBar.fallbackSource', {
          name: item.provider ? this.t(`rateProvider.${item.provider}`) : '?',
        }),
      );
    } else if (item.provider) {
      lines.push(this.t('rateBar.provider', { name: this.t(`rateProvider.${item.provider}`) }));
    }

    // Whatever feeds reported, named the way the reader knows them. Pairing a fixed label with a
    // fixed field asserted that two feeds existed; one of them sends nothing on most deployments.
    for (const reading of item.providers) {
      const pct = reading.deviationPercent;
      if (pct != null)
        lines.push(
          this.t('rateBar.providerDeviation', {
            name: this.t(`rateProvider.${reading.provider}`),
            pct: pct.toFixed(1),
          }),
        );
    }

    return lines;
  }
}
