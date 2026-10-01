import { DatePipe } from '@angular/common';
import { Component, computed, DestroyRef, inject } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DashboardService } from '@core/api/dashboard/dashboard.service';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import { SystemHealthService } from '@core/api/system-health/system-health.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import {
  getAccessLevelDisplay,
  getSubscriptionStatusDisplay,
} from '@features/admin/subscription/subscription.utils';
import {
  ChartCard,
  ChartCardConfig,
  EmptyState,
  PageHeader,
  SummaryCard,
  SummaryCardData,
} from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { interval } from 'rxjs';
import { healthStatusDisplay } from './health-status-display';
import {
  ProviderCurrencyCard,
  ProviderCurrencyData,
} from './provider-currency-card/provider-currency-card';
import { ServerChecks } from './server-checks/server-checks';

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
    ButtonDirective,
    EmptyState,
    PageHeader,
    DatePipe,
    SummaryCard,
    ProviderCurrencyCard,
    ServerChecks,
    ChartCard,
  ],
  templateUrl: './dashboard.html',
})
export class Dashboard {
  private readonly dashboardClient = inject(DashboardService);
  private readonly exchangeRatesClient = inject(ExchangeRatesService);
  private readonly systemHealthClient = inject(SystemHealthService);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();

  // Configuration
  private readonly HEALTH_CHECK_INTERVAL_MS = 30000; // 30 seconds

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice. Health is NOT suppressed — it has no inline error state, so the toast is its
  // only report.
  private readonly statsResource = rxResource({
    stream: () => this.dashboardClient.getDashboardStatistics(suppressErrors()),
  });

  // Exchange rate status (health + rates) - always returns 200
  private readonly healthResource = rxResource({
    stream: () => this.exchangeRatesClient.getExchangeRateStatus(),
  });

  // The server's own checks — database, S3, label PDFs, the rate feed watcher. Like the rate status it
  // has no inline error state, so a failed load is the toast's to report.
  private readonly serverChecksResource = rxResource({
    stream: () => this.systemHealthClient.getSystemHealth(),
  });

  protected readonly serverChecks = valueOr(this.serverChecksResource, null);
  protected readonly serverChecksLoading = computed(() => this.serverChecksResource.isLoading());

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

  /** Any of the page's three loads in flight — what the refresh button spins and waits on. */
  protected readonly refreshing = computed(
    () => this.statsLoading() || this.healthLoading() || this.serverChecksLoading(),
  );

  constructor() {
    // A wall-clock timer, not a derivation — `interval` is the one thing here that isn't reactive,
    // so it drives the two health resources directly. `reload()` is a no-op while a load is already
    // in flight, which is the behaviour we want: a poll that lands on a still-running fetch is redundant.
    interval(this.HEALTH_CHECK_INTERVAL_MS)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        this.healthResource.reload();
        this.serverChecksResource.reload();
      });
  }

  readonly healthDisplay = computed(() => {
    const status = this.health()?.status;
    return status ? healthStatusDisplay(status, this.t) : null;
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
      },
      {
        title: this.t('dashboard.totalUsers'),
        value: stats.totalUsers,
        badge: { value: stats.newUsersLast7Days, label: this.t('dashboard.last7Days') },
        icon: 'pi-users',
      },
      {
        title: this.t('dashboard.totalStores'),
        value: stats.totalStores,
        subtitle: this.t('dashboard.allTenants'),
        icon: 'pi-shop',
      },
      {
        title: this.t('dashboard.totalProducts'),
        value: stats.totalProducts,
        subtitle: this.t('dashboard.allStores'),
        icon: 'pi-box',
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
        accent: 'success',
      },
      {
        title: `${getSubscriptionStatusDisplay(this.t, 'Overdue').label}`,
        value: stats.overdueSubscriptions,
        subtitle: getAccessLevelDisplay(this.t, 'Full').label,
        icon: 'pi-clock',
        accent: 'warn',
      },
      {
        title: `${getSubscriptionStatusDisplay(this.t, 'Suspended').label}`,
        value: stats.suspendedSubscriptions,
        subtitle: getAccessLevelDisplay(this.t, 'ReadOnly').label,
        icon: 'pi-pause-circle',
        accent: 'error',
      },
      {
        title: `${getSubscriptionStatusDisplay(this.t, 'Inactive').label}`,
        value: stats.inactiveSubscriptions,
        subtitle: getAccessLevelDisplay(this.t, 'PaymentOnly').label,
        icon: 'pi-ban',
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

    return planCounts.map((p) => ({
      title: p.planName,
      value: p.count,
      subtitle: this.t('dashboard.distribution', {
        percent: Math.round((p.count / total) * 100),
      }),
      icon: 'pi-shield',
    }));
  });

  /**
   * One column per feed that actually reported, in the order the backend ranked them.
   *
   * There used to be two, named after two vendors and rendered whether or not either had sent
   * anything. On a deployment fed by one source that drew a permanently empty second column, which
   * taught everyone to read past the column that would matter if a second feed were ever added.
   * The backend now sends only the feeds it heard from — always the primary, so an outage there is
   * still visible — and this maps whatever arrives.
   */
  readonly providers = computed<ProviderCurrencyData[]>(() => {
    const data = this.health();
    if (!data) return [];

    const feeds = [
      ...new Set(data.allRates.flatMap((item) => item.providers.map((p) => p.provider))),
    ];

    return feeds.map((feed, index) => ({
      name: this.t(`rateProvider.${feed}`),
      icon: 'pi-building',
      iconColor: index === 0 ? 'text-accent-primary' : 'text-accent-info',
      currencies: data.allRates.map((item) => {
        const reading = item.providers.find((p) => p.provider === feed);

        return {
          name: item.pair,
          code: item.pair,
          rate: reading?.rate ?? undefined,
          status: reading?.status ?? 'Missing',
          // The feed serving the price, whichever one that is.
          isActive: item.provider === feed,
          // Only worth showing against a feed that is not itself fine.
          rejectionReason:
            reading?.status === 'Valid' ? undefined : (item.rejectionReason ?? undefined),
          deviationPercent: reading?.deviationPercent ?? undefined,
        };
      }),
    }));
  });

  readonly tenantChartCard = computed<ChartCardConfig | null>(() => {
    const stats = this.stats();
    if (!stats) return null;

    return {
      title: this.t('dashboard.monthlyTenants'),
      data: stats.monthlyTenantRegistrations.map((m) => ({ label: m.month, value: m.count })),
    };
  });

  readonly userChartCard = computed<ChartCardConfig | null>(() => {
    const stats = this.stats();
    if (!stats) return null;

    return {
      title: this.t('dashboard.monthlyUsers'),
      data: stats.monthlyUserRegistrations.map((m) => ({ label: m.month, value: m.count })),
    };
  });

  /** Reload everything on the page: the figures, the rate status and the server checks. */
  refresh(): void {
    this.statsResource.reload();
    this.healthResource.reload();
    this.serverChecksResource.reload();
  }
}
