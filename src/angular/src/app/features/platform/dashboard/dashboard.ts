import { CommonModule, DatePipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  DashboardClient,
  DashboardStatisticsDto,
  ExchangeRatesClient,
  ExchangeRateStatusDto,
  HealthStatus,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import {
  getAccessLevelDisplay,
  getSubscriptionPlanDisplay,
  getSubscriptionStatusDisplay,
} from '@features/admin/subscription/subscription.utils';
import {
  ChartCard,
  ChartCardConfig,
  PageHeaderComponent,
  SummaryCard,
  SummaryCardData,
} from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { interval } from 'rxjs';
import { CurrencyCardData } from './currency-status-card/currency-status-card';
import {
  ProviderCurrencyCardComponent,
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
 * - Automatic polling with effect (no manual cleanup needed)
 * - Signal-based reactivity throughout
 */
@Component({
  selector: 'app-dashboard',
  imports: [
    CommonModule,
    CardModule,
    TableModule,
    TagModule,
    SkeletonModule,
    ButtonModule,
    PageHeaderComponent,
    DatePipe,
    SummaryCard,
    ProviderCurrencyCardComponent,
    ChartCard,
  ],
  templateUrl: './dashboard.html',
})
export class Dashboard {
  private readonly dashboardClient = inject(DashboardClient);
  private readonly exchangeRatesClient = inject(ExchangeRatesClient);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();

  // Configuration
  private readonly HEALTH_CHECK_INTERVAL_MS = 30000; // 30 seconds

  // Triggers for manual refresh
  private readonly refreshStatsTrigger = signal(0);
  private readonly refreshHealthTrigger = signal(0);

  // Dashboard statistics - rxResource for consistency
  private readonly statsResource = rxResource<DashboardStatisticsDto, number>({
    params: () => this.refreshStatsTrigger(),
    stream: () => this.dashboardClient.getDashboardStatistics(),
  });

  // Exchange rate status (health + rates) - always returns 200
  private readonly healthResource = rxResource<ExchangeRateStatusDto, number>({
    params: () => this.refreshHealthTrigger(),
    stream: () => this.exchangeRatesClient.getExchangeRateStatus(),
  });

  // Expose resource data as computed signals
  readonly stats = computed(() => this.statsResource.value());
  readonly statsLoading = computed(() => this.statsResource.isLoading());
  readonly statsError = computed(() => this.statsResource.error());

  readonly health = computed(() => this.healthResource.value() ?? null);
  readonly healthLoading = computed(() => this.healthResource.isLoading());

  // Automatic health polling with proper cleanup
  constructor() {
    // Auto-refresh health every 30 seconds with proper cleanup

    interval(this.HEALTH_CHECK_INTERVAL_MS)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        this.refreshHealthTrigger.update((v) => v + 1);
      });
  }

  // Computed properties for health display - elegant & cached
  readonly healthDisplay = computed(() => {
    const status = this.health()?.status;
    return status ? this.getHealthStatusDisplay(status) : null;
  });

  // Computed data for reusable components
  readonly summaryCards = computed<SummaryCardData[]>(() => {
    const stats = this.stats();
    if (!stats) return [];

    return [
      {
        title: this.t('dashboard.totalTenants'),
        value: stats.totalTenants,
        badge: { value: stats.newTenantsLast7Days, label: this.t('dashboard.last7Days') },
        icon: 'pi-building',
        iconColor: 'emerald',
      },
      {
        title: this.t('dashboard.totalUsers'),
        value: stats.totalUsers,
        badge: { value: stats.newUsersLast7Days, label: this.t('dashboard.last7Days') },
        icon: 'pi-users',
        iconColor: 'blue',
      },
      {
        title: this.t('dashboard.totalStores'),
        value: stats.totalStores,
        subtitle: this.t('dashboard.allTenants'),
        icon: 'pi-shop',
        iconColor: 'purple',
      },
      {
        title: this.t('dashboard.totalProducts'),
        value: stats.totalProducts,
        subtitle: this.t('dashboard.allStores'),
        icon: 'pi-box',
        iconColor: 'orange',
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
        iconColor: 'teal',
      },
      {
        title: `${getSubscriptionStatusDisplay(this.t, 'Overdue').label}`,
        value: stats.overdueSubscriptions,
        subtitle: getAccessLevelDisplay(this.t, 'Full').label,
        icon: 'pi-clock',
        iconColor: 'amber',
      },
      {
        title: `${getSubscriptionStatusDisplay(this.t, 'Suspended').label}`,
        value: stats.suspendedSubscriptions,
        subtitle: getAccessLevelDisplay(this.t, 'ReadOnly').label,
        icon: 'pi-pause-circle',
        iconColor: 'sky',
      },
      {
        title: `${getSubscriptionStatusDisplay(this.t, 'Inactive').label}`,
        value: stats.inactiveSubscriptions,
        subtitle: getAccessLevelDisplay(this.t, 'PaymentOnly').label,
        icon: 'pi-ban',
        iconColor: 'red',
      },
    ];
  });

  // Subscription plan distribution cards
  readonly planCards = computed<SummaryCardData[]>(() => {
    const stats = this.stats();
    if (!stats) return [];

    const total = stats.basicPlanCount + stats.proPlanCount + stats.enterprisePlanCount;
    if (total === 0) return [];

    return [
      {
        title: `${getSubscriptionPlanDisplay(this.t, 'Basic').label}`,
        value: stats.basicPlanCount,
        subtitle: this.t('dashboard.distribution', {
          percent: total > 0 ? Math.round((stats.basicPlanCount / total) * 100) : 0,
        }),
        icon: 'pi-shield',
        iconColor: 'slate',
      },
      {
        title: `${getSubscriptionPlanDisplay(this.t, 'Pro').label}`,
        value: stats.proPlanCount,
        subtitle: this.t('dashboard.distribution', {
          percent: total > 0 ? Math.round((stats.proPlanCount / total) * 100) : 0,
        }),
        icon: 'pi-star',
        iconColor: 'pink',
      },
      {
        title: `${getSubscriptionPlanDisplay(this.t, 'Enterprise').label}`,
        value: stats.enterprisePlanCount,
        subtitle: this.t('dashboard.distribution', {
          percent: total > 0 ? Math.round((stats.enterprisePlanCount / total) * 100) : 0,
        }),
        icon: 'pi-crown',
        iconColor: 'indigo',
      },
    ];
  });

  readonly haremCurrencies = computed<CurrencyCardData[]>(() => {
    const data = this.health();
    if (!data) return [];

    return [
      {
        name: this.t('dashboard.gold'),
        code: 'XAU/TRY',
        rate: data.goldTry.harem.rate ?? undefined,
        status: data.goldTry.harem.status,
        isActive: !data.goldTry.isFallback,
        rejectionReason: data.goldTry.rejectionReason ?? undefined,
        deviationPercent: data.goldTry.harem.deviationPercent ?? undefined,
      },
      {
        name: this.t('dashboard.silver'),
        code: 'XAG/TRY',
        rate: data.silverTry.harem.rate ?? undefined,
        status: data.silverTry.harem.status,
        isActive: !data.silverTry.isFallback,
        rejectionReason: data.silverTry.rejectionReason ?? undefined,
        deviationPercent: data.silverTry.harem.deviationPercent ?? undefined,
      },
      {
        name: this.t('dashboard.dollar'),
        code: 'USD/TRY',
        rate: data.usdTry.harem.rate ?? undefined,
        status: data.usdTry.harem.status,
        isActive: !data.usdTry.isFallback,
        rejectionReason: data.usdTry.rejectionReason ?? undefined,
        deviationPercent: data.usdTry.harem.deviationPercent ?? undefined,
      },
      {
        name: this.t('dashboard.euro'),
        code: 'EUR/TRY',
        rate: data.eurTry.harem.rate ?? undefined,
        status: data.eurTry.harem.status,
        isActive: !data.eurTry.isFallback,
        rejectionReason: data.eurTry.rejectionReason ?? undefined,
        deviationPercent: data.eurTry.harem.deviationPercent ?? undefined,
      },
    ];
  });

  readonly altinkaynakCurrencies = computed<CurrencyCardData[]>(() => {
    const data = this.health();
    if (!data) return [];

    return [
      {
        name: this.t('dashboard.gold'),
        code: 'XAU/TRY',
        rate: data.goldTry.altinkaynak.rate ?? undefined,
        status: data.goldTry.altinkaynak.status,
        isActive: data.goldTry.isFallback,
        rejectionReason:
          data.goldTry.altinkaynak.status === 'Valid'
            ? undefined
            : (data.goldTry.rejectionReason ?? undefined),
        deviationPercent: data.goldTry.altinkaynak.deviationPercent ?? undefined,
      },
      {
        name: this.t('dashboard.silver'),
        code: 'XAG/TRY',
        rate: data.silverTry.altinkaynak.rate ?? undefined,
        status: data.silverTry.altinkaynak.status,
        isActive: data.silverTry.isFallback,
        rejectionReason:
          data.silverTry.altinkaynak.status === 'Valid'
            ? undefined
            : (data.silverTry.rejectionReason ?? undefined),
        deviationPercent: data.silverTry.altinkaynak.deviationPercent ?? undefined,
      },
      {
        name: this.t('dashboard.dollar'),
        code: 'USD/TRY',
        rate: data.usdTry.altinkaynak.rate ?? undefined,
        status: data.usdTry.altinkaynak.status,
        isActive: data.usdTry.isFallback,
        rejectionReason:
          data.usdTry.altinkaynak.status === 'Valid'
            ? undefined
            : (data.usdTry.rejectionReason ?? undefined),
        deviationPercent: data.usdTry.altinkaynak.deviationPercent ?? undefined,
      },
      {
        name: this.t('dashboard.euro'),
        code: 'EUR/TRY',
        rate: data.eurTry.altinkaynak.rate ?? undefined,
        status: data.eurTry.altinkaynak.status,
        isActive: data.eurTry.isFallback,
        rejectionReason:
          data.eurTry.altinkaynak.status === 'Valid'
            ? undefined
            : (data.eurTry.rejectionReason ?? undefined),
        deviationPercent: data.eurTry.altinkaynak.deviationPercent ?? undefined,
      },
    ];
  });

  readonly providers = computed<ProviderCurrencyData[]>(() => [
    {
      name: 'Harem Altın',
      icon: 'pi-building',
      iconColor: 'text-amber-600',
      currencies: this.haremCurrencies(),
    },
    {
      name: 'Altınkaynak',
      icon: 'pi-building',
      iconColor: 'text-blue-600',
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
    };
  });

  /**
   * Reload both dashboard data and health information
   * Triggers both rxResource loaders
   */
  refresh(): void {
    this.refreshStatsTrigger.update((v) => v + 1);
    this.refreshHealthTrigger.update((v) => v + 1);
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
