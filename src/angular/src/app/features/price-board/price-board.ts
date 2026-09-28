import { DatePipe, DecimalPipe, formatNumber, NgOptimizedImage } from '@angular/common';
import {
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  LOCALE_ID,
  signal,
  untracked,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import type {
  CoinRateDto,
  DisplayCurrency,
  ExchangeRateStatusDto,
  GetMetalGramRateParams,
  RateItem,
} from '@core/api/models';
import { SettlementUnit } from '@core/api/models';
import { ValuationSettingsService } from '@core/api/valuation-settings/valuation-settings.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { formatMoney } from '@shared/money';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';
import { Tooltip } from 'primeng/tooltip';

export type PriceTrend = 'up' | 'down' | null;

export interface DisplayCoinRow {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly pureGoldGrams: number;
  readonly buyPriceFormatted: string | null;
  readonly sellPriceFormatted: string | null;
  readonly buyTrend: PriceTrend;
  readonly sellTrend: PriceTrend;
}

export interface DisplayForexRow {
  readonly key: string;
  readonly pair: string;
  readonly title: string;
  readonly priceFormatted: string | null;
  readonly baseSymbol: string;
  readonly quoteSymbol: string;
  readonly trend: PriceTrend;
}

/** Refresh cadence in milliseconds: exactly once every minute. */
const REFRESH_INTERVAL_MS = 60_000;

/** Duration in ms for the trend indicator (up/down arrow and flash) before vanishing. */
const TREND_DISPLAY_DURATION_MS = 3_000;

type TargetForexPair = 'USD/TRY' | 'EUR/TRY' | 'EUR/USD' | 'GBP/TRY';

/**
 * Customer-facing showcase & TV price board for gold coin rates and forex pairs.
 *
 * Runs full-screen on in-store TV monitors or kiosks without AppShell chrome.
 * Re-reads valuation coin settings, metal rate, and forex rates every 60 seconds.
 */
@Component({
  selector: 'app-price-board',
  imports: [
    DatePipe,
    DecimalPipe,
    NgOptimizedImage,
    ButtonDirective,
    Skeleton,
    Tooltip,
  ],
  templateUrl: './price-board.html',
  styleUrl: './price-board.css',
})
export class PriceBoard {
  protected readonly t = injectT();
  private readonly router = inject(Router);
  private readonly locale = inject(LOCALE_ID);
  private readonly lookup = inject(LookupData);
  private readonly valuationService = inject(ValuationSettingsService);
  private readonly exchangeRateService = inject(ExchangeRatesService);
  private readonly destroyRef = inject(DestroyRef);

  /** Current live clock ticking every second for the TV header. */
  protected readonly now = signal(new Date());

  /** Timestamp of the last successful data refresh. */
  protected readonly lastUpdatedAt = signal(new Date());

  /** Fullscreen state of the document. */
  protected readonly isFullscreen = signal(false);

  /** Pulse animation trigger on rate updates. */
  protected readonly isFlashing = signal(false);

  /** Active temporary trends for coins (buy & sell). */
  protected readonly coinTrends = signal<Map<number, { buy: PriceTrend; sell: PriceTrend }>>(new Map());

  /** Active temporary trends for forex rates. */
  protected readonly forexTrends = signal<Map<string, PriceTrend>>(new Map());

  /** Active temporary trend for live pure gold gram rate. */
  protected readonly pureGoldTrend = signal<PriceTrend>(null);

  // Previous numeric values for change diffing
  private readonly prevCoinValues = new Map<number, { buy: number | null; sell: number | null }>();
  private readonly prevForexValues = new Map<string, number | null>();
  private prevPureGoldValue: number | null = null;
  private trendTimer: ReturnType<typeof setTimeout> | null = null;

  // 1. Valuation settings resource (coins & multipliers)
  private readonly settingsResource = rxResource({
    params: () => ({}),
    stream: () => this.valuationService.getValuationSettings(suppressErrors()),
  });

  // 2. Pure gold gram rate resource
  private readonly rateResource = rxResource({
    params: (): GetMetalGramRateParams => ({
      Unit: SettlementUnit.PureGoldGram,
      Currency: this.lookup.preferredCurrency(),
    }),
    stream: ({ params }) => this.exchangeRateService.getMetalGramRate(params),
  });

  // 3. Forex and currency status resource
  private readonly statusResource = rxResource<ExchangeRateStatusDto, void>({
    stream: () => this.exchangeRateService.getExchangeRateStatus(suppressErrors()),
  });

  private readonly settings = valueOr(this.settingsResource, null);
  private readonly rateData = valueOr(this.rateResource, null);
  private readonly statusData = valueOr(this.statusResource, null);

  protected readonly isLoading = computed(
    () =>
      this.settingsResource.isLoading() ||
      this.rateResource.isLoading() ||
      this.statusResource.isLoading(),
  );

  protected readonly currency = computed<DisplayCurrency>(() =>
    this.lookup.preferredCurrency(),
  );

  /** Live pure gold gram price formatted. */
  protected readonly pureGoldGramPrice = computed<string | null>(() => {
    const rate = this.rateData()?.gramRate;
    if (rate == null) return null;
    return formatMoney(rate, this.locale, this.currency());
  });

  /** Calculated coin rows index-aligned with tenant's coin configuration. */
  protected readonly coins = computed<DisplayCoinRow[]>(() => {
    const coinRates = this.settings()?.coinRates ?? [];
    const gramRate = this.rateData()?.gramRate ?? null;
    const curr = this.currency();
    const trends = this.coinTrends();

    return coinRates.map((coin) => {
      const buyPrice =
        gramRate != null && coin.buyPureGoldGrams != null
          ? formatMoney(coin.buyPureGoldGrams * gramRate, this.locale, curr)
          : null;

      const sellPrice =
        gramRate != null && coin.sellPureGoldGrams != null
          ? formatMoney(coin.sellPureGoldGrams * gramRate, this.locale, curr)
          : null;

      const coinTrend = trends.get(coin.goldCoinId);

      return {
        id: coin.goldCoinId,
        code: coin.code,
        name: this.t(`goldCoin.${coin.code}`),
        pureGoldGrams: coin.pureGoldGrams,
        buyPriceFormatted: buyPrice,
        sellPriceFormatted: sellPrice,
        buyTrend: coinTrend?.buy ?? null,
        sellTrend: coinTrend?.sell ?? null,
      };
    });
  });

  /** Currencies list: USD/TL, EUR/TL, EUR/USD, GBP/TL */
  protected readonly forexRates = computed<DisplayForexRow[]>(() => {
    const status = this.statusData();
    const allRates = status?.allRates ?? [];
    const trends = this.forexTrends();

    const findRate = (targetPair: string): RateItem | undefined => {
      // 1. Direct match in allRates
      const direct = allRates.find(
        (r) => r.pair.toLowerCase() === targetPair.toLowerCase(),
      );
      if (direct) return direct;

      // 2. Fallback to fiat1 / fiat2 if pair matches
      if (status?.fiat1 && status.fiat1.pair === targetPair) return status.fiat1;
      if (status?.fiat2 && status.fiat2.pair === targetPair) return status.fiat2;

      return undefined;
    };

    const formatPairPrice = (pair: string, price: number | null | undefined): string | null => {
      if (price == null) return null;
      if (pair === 'EUR/USD') {
        return formatNumber(price, this.locale, '1.4-4');
      }
      return `${formatNumber(price, this.locale, '1.2-4')} ₺`;
    };

    const definitions: {
      pair: TargetForexPair;
      title: string;
      baseSymbol: string;
      quoteSymbol: string;
    }[] = [
      { pair: 'USD/TRY', title: 'USD / TL', baseSymbol: '$', quoteSymbol: '₺' },
      { pair: 'EUR/TRY', title: 'EUR / TL', baseSymbol: '€', quoteSymbol: '₺' },
      { pair: 'EUR/USD', title: 'EUR / USD', baseSymbol: '€', quoteSymbol: '$' },
      { pair: 'GBP/TRY', title: 'GBP / TL', baseSymbol: '£', quoteSymbol: '₺' },
    ];

    return definitions.map(({ pair, title, baseSymbol, quoteSymbol }) => {
      const item = findRate(pair);
      return {
        key: pair,
        pair,
        title,
        baseSymbol,
        quoteSymbol,
        priceFormatted: formatPairPrice(pair, item?.price),
        trend: trends.get(pair) ?? null,
      };
    });
  });

  constructor() {
    // 1. Live second clock
    const clockTimer = setInterval(() => {
      this.now.set(new Date());
    }, 1000);

    // 2. 60-second periodic data refresh loop
    const refreshTimer = setInterval(() => {
      this.refreshData();
    }, REFRESH_INTERVAL_MS);

    // 3. Fullscreen change listener
    const onFullscreenChange = () => {
      this.isFullscreen.set(Boolean(document.fullscreenElement));
    };
    document.addEventListener('fullscreenchange', onFullscreenChange);

    // 4. Rate change diffing effect
    effect(() => {
      const rate = this.rateData();
      const settings = this.settings();
      const status = this.statusData();

      untracked(() => {
        this.updateTrends(rate?.gramRate ?? null, settings?.coinRates ?? [], status);
      });
    });

    this.destroyRef.onDestroy(() => {
      clearInterval(clockTimer);
      clearInterval(refreshTimer);
      if (this.trendTimer) clearTimeout(this.trendTimer);
      document.removeEventListener('fullscreenchange', onFullscreenChange);
    });
  }

  private updateTrends(
    gramRate: number | null,
    coinRates: readonly CoinRateDto[],
    status: ExchangeRateStatusDto | null,
  ): void {
    const newCoinTrends = new Map<number, { buy: PriceTrend; sell: PriceTrend }>();
    const newForexTrends = new Map<string, PriceTrend>();
    let newGoldTrend: PriceTrend = null;
    let hasAnyChange = false;

    // 1. Pure Gold Gram trend
    if (gramRate != null && this.prevPureGoldValue != null) {
      if (gramRate > this.prevPureGoldValue) {
        newGoldTrend = 'up';
        hasAnyChange = true;
      } else if (gramRate < this.prevPureGoldValue) {
        newGoldTrend = 'down';
        hasAnyChange = true;
      }
    }
    if (gramRate != null) {
      this.prevPureGoldValue = gramRate;
    }

    // 2. Coin buy / sell trends
    for (const coin of coinRates) {
      const currentBuy =
        gramRate != null && coin.buyPureGoldGrams != null
          ? coin.buyPureGoldGrams * gramRate
          : null;
      const currentSell =
        gramRate != null && coin.sellPureGoldGrams != null
          ? coin.sellPureGoldGrams * gramRate
          : null;

      const prev = this.prevCoinValues.get(coin.goldCoinId);
      let buyTrend: PriceTrend = null;
      let sellTrend: PriceTrend = null;

      if (prev && currentBuy != null && prev.buy != null) {
        if (currentBuy > prev.buy) buyTrend = 'up';
        else if (currentBuy < prev.buy) buyTrend = 'down';
      }
      if (prev && currentSell != null && prev.sell != null) {
        if (currentSell > prev.sell) sellTrend = 'up';
        else if (currentSell < prev.sell) sellTrend = 'down';
      }

      if (buyTrend || sellTrend) {
        hasAnyChange = true;
        newCoinTrends.set(coin.goldCoinId, { buy: buyTrend, sell: sellTrend });
      }

      this.prevCoinValues.set(coin.goldCoinId, { buy: currentBuy, sell: currentSell });
    }

    // 3. Forex trends
    const pairs: TargetForexPair[] = ['USD/TRY', 'EUR/TRY', 'EUR/USD', 'GBP/TRY'];
    const allRates = status?.allRates ?? [];
    for (const pair of pairs) {
      const item =
        allRates.find((r) => r.pair.toLowerCase() === pair.toLowerCase()) ??
        (status?.fiat1?.pair === pair
          ? status.fiat1
          : status?.fiat2?.pair === pair
            ? status.fiat2
            : undefined);
      const currentPrice = item?.price ?? null;
      const prevPrice = this.prevForexValues.get(pair);

      let trend: PriceTrend = null;
      if (prevPrice != null && currentPrice != null) {
        if (currentPrice > prevPrice) trend = 'up';
        else if (currentPrice < prevPrice) trend = 'down';
      }

      if (trend) {
        hasAnyChange = true;
        newForexTrends.set(pair, trend);
      }
      if (currentPrice != null) {
        this.prevForexValues.set(pair, currentPrice);
      }
    }

    if (hasAnyChange) {
      this.coinTrends.set(newCoinTrends);
      this.forexTrends.set(newForexTrends);
      this.pureGoldTrend.set(newGoldTrend);

      if (this.trendTimer) clearTimeout(this.trendTimer);
      this.trendTimer = setTimeout(() => {
        this.coinTrends.set(new Map());
        this.forexTrends.set(new Map());
        this.pureGoldTrend.set(null);
      }, TREND_DISPLAY_DURATION_MS);
    }
  }

  protected refreshData(): void {
    this.settingsResource.reload();
    this.rateResource.reload();
    this.statusResource.reload();
    this.lastUpdatedAt.set(new Date());

    // Flash animation feedback
    this.isFlashing.set(true);
    setTimeout(() => this.isFlashing.set(false), 1200);
  }

  protected toggleFullscreen(): void {
    if (!document.fullscreenElement) {
      void document.documentElement.requestFullscreen().catch((err: unknown) => {
        console.warn('Failed to enter fullscreen:', err);
      });
    } else {
      void document.exitFullscreen().catch((err: unknown) => {
        console.warn('Failed to exit fullscreen:', err);
      });
    }
  }

  protected exit(): void {
    if (document.fullscreenElement) {
      void document.exitFullscreen().catch((err: unknown) => {
        console.warn('Failed to exit fullscreen:', err);
      });
    }
    void this.router.navigate(['/home']);
  }
}
