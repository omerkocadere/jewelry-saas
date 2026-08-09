import { DatePipe } from '@angular/common';
import { HttpContext } from '@angular/common/http';
import { Component, computed, DestroyRef, inject } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DashboardService } from '@core/api/dashboard/dashboard.service';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import type { HealthStatus } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import {
  getAccessLevelDisplay,
  getSubscriptionStatusDisplay,
} from '@features/admin/subscription/subscription.utils';
import { ChartCard, ChartCardConfig, PageHeader, SummaryCard, SummaryCardData } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { interval } from 'rxjs';
import { CurrencyCardData } from './currency-status-card/currency-status-card';
import {
  ProviderCurrencyCard,
  ProviderCurrencyData,
} from './provider-currency-card/provider-currency-card';

/**
 * Type-safe health status display configuration
 */
interface HealthStatusDisplay {
  label: string;
  severity: 'success' | 'warn' | 'danger';
  icon: string;
}

/**
 * SuperAdmin Dashboard Component
 *
 * - Consistent pattern for stats and health monitoring
 * - Health polling via `interval` + `takeUntilDestroyed` (no manual cleanup needed)
 * - Signal-based reactivity throughout
 */
@Component({
  selector: 'app-dashboard',
  imports: [
    CardModule,
    TableModule,
    TagModule,
    SkeletonModule,
    ButtonModule,
    PageHeader,
    DatePipe,
    SummaryCard,
    ProviderCurrencyCard,
    ChartCard,
  ],
  templateUrl: './dashboard.html',
})
export class Dashboard {
  private readonly dashboardClient = inject(DashboardService);
  private readonly exchangeRatesClient = inject(ExchangeRatesService);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();

  // Configuration
  private readonly HEALTH_CHECK_INTERVAL_MS = 30000; // 30 seconds

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice. Health is NOT suppressed — it has no inline error state, so the toast is its
  // only report.
  private readonly statsResource = rxResource({
    stream: () =>
      this.dashboardClient.getDashboardStatistics({
        context: new HttpContext().set(SUPPRESS_ERRORS, 'all'),
      }),
  });

  // Exchange rate status (health + rates) - always returns 200
  private readonly healthResource = rxResource({
    stream: () => this.exchangeRatesClient.getExchangeRateStatus(),
  });

  // `hasValue()` guard on both: reading `value()` of an errored resource THROWS
  // (ResourceValueError). The template reads these while rendering, so an unguarded read on a failed
  // fetch takes the whole view down before the inline error banner below it can paint.
  readonly stats = computed(() =>
    this.statsResource.hasValue() ? this.statsResource.value() : null,
  );
  readonly statsLoading = computed(() => this.statsResource.isLoading());
  /** Load failed — the template says so in the user's language; the raw error is for the console. */
  readonly statsFailed = computed(() => this.statsResource.error() !== undefined);

  readonly health = computed(() =>
    this.healthResource.hasValue() ? this.healthResource.value() : null,
  );
  readonly healthLoading = computed(() => this.healthResource.isLoading());

  constructor() {
    // A wall-clock timer, not a derivation — `interval` is the one thing here that isn't reactive,
    // so it drives the resource directly. `reload()` is a no-op while a load is already in flight,
    // which is the behaviour we want: a poll that lands on a still-running fetch is redundant.
    interval(this.HEALTH_CHECK_INTERVAL_MS)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.healthResource.reload());
  }

  readonly healthDisplay = computed(() => {
    const status = this.health()?.status;
    return status ? this.getHealthStatusDisplay(status) : null;
  });

  readonly summaryCards = computed<SummaryCardData[]>(() => {
    const stats = this.stats();
    if (!stats) return [];

    return [
      {
        title: this.t('dashboard.totalTenants'),
        value: stats.totalTenants,
        badge: { value: stats.newTenantsLast7Days, label: this.t('dashboard.last7Days') },
        icon: 'pi-building',
        iconColor: 'success',
      },
      {
        title: this.t('dashboard.totalUsers'),
        value: stats.totalUsers,
        badge: { value: stats.newUsersLast7Days, label: this.t('dashboard.last7Days') },
        icon: 'pi-users',
        iconColor: 'info',
      },
      {
        title: this.t('dashboard.totalStores'),
        value: stats.totalStores,
        subtitle: this.t('dashboard.allTenants'),
        icon: 'pi-shop',
        iconColor: 'help',
      },
      {
        title: this.t('dashboard.totalProducts'),
        value: stats.totalProducts,
        subtitle: this.t('dashboard.allStores'),
        icon: 'pi-box',
        iconColor: 'teal',
      },
    ];
  });

  // Subscription health cards - uses direct DTO properties
  readonly subscriptionCards = computed<SummaryCardData[]>(() => {
    const stats = this.stats();
    if (!stats) return [];

    return [
      {
        title: `${getSubscriptionStatusDisplay(this.t, 'Active').label}`,
        value: stats.activeSubscriptions,
        subtitle: getAccessLevelDisplay(this.t, 'Full').label,
        icon: 'pi-check-circle',
        iconColor: 'success',
      },
      {
        title: `${getSubscriptionStatusDisplay(this.t, 'Overdue').label}`,
        value: stats.overdueSubscriptions,
        subtitle: getAccessLevelDisplay(this.t, 'Full').label,
        icon: 'pi-clock',
        iconColor: 'warn',
      },
      {
        title: `${getSubscriptionStatusDisplay(this.t, 'Suspended').label}`,
        value: stats.suspendedSubscriptions,
        subtitle: getAccessLevelDisplay(this.t, 'ReadOnly').label,
        icon: 'pi-pause-circle',
        iconColor: 'error',
      },
      {
        title: `${getSubscriptionStatusDisplay(this.t, 'Inactive').label}`,
        value: stats.inactiveSubscriptions,
        subtitle: getAccessLevelDisplay(this.t, 'PaymentOnly').label,
        icon: 'pi-ban',
        iconColor: 'neutral',
      },
    ];
  });

  // Subscription plan distribution cards (dynamic — driven by DB-managed plans)
  readonly planCards = computed<SummaryCardData[]>(() => {
    const stats = this.stats();
    if (!stats) return [];

    const planCounts = stats.planCounts ?? [];
    const total = planCounts.reduce((sum, p) => sum + p.count, 0);
    if (total === 0) return [];

    // Rotate through a small palette of icon colors for variety
    const palette: SummaryCardData['iconColor'][] = [
      'neutral',
      'pink',
      'indigo',
      'teal',
      'primary',
    ];

    return planCounts.map((p, idx) => ({
      title: p.planName,
      value: p.count,
      subtitle: this.t('dashboard.distribution', {
        percent: Math.round((p.count / total) * 100),
      }),
      icon: 'pi-shield',
      iconColor: palette[idx % palette.length],
    }));
  });

  readonly haremCurrencies = computed<CurrencyCardData[]>(() => {
    const data = this.health();
    if (!data) return [];

    return data.allRates.map((item) => ({
      name: item.pair,
      code: item.pair,
      rate: item.harem.rate ?? undefined,
      status: item.harem.status,
      isActive: !item.isFallback,
      rejectionReason: item.rejectionReason ?? undefined,
      deviationPercent: item.harem.deviationPercent ?? undefined,
    }));
  });

  readonly altinkaynakCurrencies = computed<CurrencyCardData[]>(() => {
    const data = this.health();
    if (!data) return [];

    return data.allRates.map((item) => ({
      name: item.pair,
      code: item.pair,
      rate: item.altinkaynak.rate ?? undefined,
      status: item.altinkaynak.status,
      isActive: item.isFallback,
      rejectionReason:
        item.altinkaynak.status === 'Valid' ? undefined : (item.rejectionReason ?? undefined),
      deviationPercent: item.altinkaynak.deviationPercent ?? undefined,
    }));
  });

  readonly providers = computed<ProviderCurrencyData[]>(() => [
    {
      name: 'Harem Altın',
      icon: 'pi-building',
      iconColor: 'text-accent-primary',
      currencies: this.haremCurrencies(),
    },
    {
      name: 'Altınkaynak',
      icon: 'pi-building',
      iconColor: 'text-accent-info',
      currencies: this.altinkaynakCurrencies(),
    },
  ]);

  readonly tenantChartCard = computed<ChartCardConfig | null>(() => {
    const stats = this.stats();
    if (!stats) return null;

    return {
      title: this.t('dashboard.monthlyTenants'),
      subtitle: this.t('dashboard.last12Months'),
      data: stats.monthlyTenantRegistrations.map((m) => ({ label: m.month, value: m.count })),
      color: 'emerald',
      valueSuffix: this.t('common.pieces'),
    };
  });

  readonly userChartCard = computed<ChartCardConfig | null>(() => {
    const stats = this.stats();
    if (!stats) return null;

    return {
      title: this.t('dashboard.monthlyUsers'),
      subtitle: this.t('dashboard.last12Months'),
      data: stats.monthlyUserRegistrations.map((m) => ({ label: m.month, value: m.count })),
      color: 'sky',
      valueSuffix: this.t('common.pieces'),
    };
  });

  /**
   * Reload both dashboard data and health information
   * Triggers both rxResource loaders
   */
  refresh(): void {
    this.statsResource.reload();
    this.healthResource.reload();
  }

  /**
   * Get display configuration for health status
   * Maps HealthStatus type to PrimeNG tag properties
   *
   * @private - Use healthDisplay() computed signal instead for better performance
   */
  private getHealthStatusDisplay(status: HealthStatus): HealthStatusDisplay {
    switch (status) {
      case 'Healthy':
        return {
          label: this.t('dashboard.healthHealthy'),
          severity: 'success',
          icon: 'pi pi-check-circle',
        };
      case 'Degraded':
        return {
          label: this.t('dashboard.healthDegraded'),
          severity: 'warn',
          icon: 'pi pi-exclamation-triangle',
        };
      case 'Unhealthy':
        return {
          label: this.t('dashboard.healthUnhealthy'),
          severity: 'danger',
          icon: 'pi pi-times-circle',
        };
      default:
        // Exhaustiveness check - TypeScript will error if new status added
        status satisfies never;
        return {
          label: this.t('dashboard.healthUnknown'),
          severity: 'warn',
          icon: 'pi pi-question-circle',
        };
    }
  }
}
