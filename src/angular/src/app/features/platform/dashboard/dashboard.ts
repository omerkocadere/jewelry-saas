import { CommonModule, DatePipe } from '@angular/common';
import { HttpStatusCode } from '@angular/common/http';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  DashboardClient,
  HealthClient,
  DashboardStatisticsDto,
  HealthDto,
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
import { interval, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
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
  private readonly healthClient = inject(HealthClient);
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

  // Health monitoring - rxResource (simplified, no unnecessary params wrapper)
  private readonly healthResource = rxResource<HealthDto | null, number>({
    params: () => this.refreshHealthTrigger(),
    stream: () =>
      this.healthClient.getHealth().pipe(
        catchError((err) => {
          // Backend may return 503 with valid HealthDto (Degraded status)
          if (
            err.status === HttpStatusCode.ServiceUnavailable &&
            err.result &&
            typeof err.result === 'object'
          ) {
            return of(err.result as HealthDto);
          }
          // For other errors, return null (skeleton shown)
          console.warn('Health check failed:', err);
          return of(null);
        }),
      ),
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
        title: 'Toplam Kiracı',
        value: stats.totalTenants,
        badge: { value: stats.newTenantsLast7Days, label: 'son 7 gün' },
        icon: 'pi-building',
        iconColor: 'emerald',
      },
      {
        title: 'Toplam Kullanıcı',
        value: stats.totalUsers,
        badge: { value: stats.newUsersLast7Days, label: 'son 7 gün' },
        icon: 'pi-users',
        iconColor: 'blue',
      },
      {
        title: 'Toplam Mağaza',
        value: stats.totalStores,
        subtitle: 'Tüm kiracılar',
        icon: 'pi-shop',
        iconColor: 'purple',
      },
      {
        title: 'Toplam Ürün',
        value: stats.totalProducts,
        subtitle: 'Tüm mağazalar',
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
        subtitle: `${total > 0 ? Math.round((stats.basicPlanCount / total) * 100) : 0}% dağılım`,
        icon: 'pi-shield',
        iconColor: 'slate',
      },
      {
        title: `${getSubscriptionPlanDisplay(this.t, 'Pro').label}`,
        value: stats.proPlanCount,
        subtitle: `${total > 0 ? Math.round((stats.proPlanCount / total) * 100) : 0}% dağılım`,
        icon: 'pi-star',
        iconColor: 'pink',
      },
      {
        title: `${getSubscriptionPlanDisplay(this.t, 'Enterprise').label}`,
        value: stats.enterprisePlanCount,
        subtitle: `${
          total > 0 ? Math.round((stats.enterprisePlanCount / total) * 100) : 0
        }% dağılım`,
        icon: 'pi-crown',
        iconColor: 'indigo',
      },
    ];
  });

  readonly haremCurrencies = computed<CurrencyCardData[]>(() => {
    const health = this.health();
    if (!health?.gold) return [];

    return [
      {
        name: 'Altın',
        code: 'XAU/TRY',
        rate: health.gold.haremRate ?? undefined,
        status: health.gold.haremStatus,
        isActive: health.gold.preferredProvider === 'Harem',
        rejectionReason: health.gold.rejectionReason ?? undefined,
      },
      {
        name: 'Dolar',
        code: 'USD/TRY',
        rate: health.usd?.haremRate ?? undefined,
        status: health.usd?.haremStatus ?? 'Missing',
        isActive: health.usd?.preferredProvider === 'Harem',
        rejectionReason: health.usd?.rejectionReason ?? undefined,
      },
    ];
  });

  readonly altinkaynakCurrencies = computed<CurrencyCardData[]>(() => {
    const health = this.health();
    if (!health?.gold) return [];

    // Altinkaynak only provides Gold (XAU/TRY), not USD
    return [
      {
        name: 'Altın',
        code: 'XAU/TRY',
        rate: health.gold.altinkaynakRate ?? undefined,
        status: health.gold.altinkaynakStatus,
        isActive: health.gold.preferredProvider === 'Altinkaynak',
        rejectionReason: health.gold.rejectionReason ?? undefined,
      },
    ];
  });

  readonly providers = computed<ProviderCurrencyData[]>(() => [
    {
      name: 'Harem Altın',
      icon: 'pi-building',
      iconColor: 'text-amber-600',
      currencies: this.haremCurrencies(),
      colSpan: 2,
    },
    {
      name: 'Altınkaynak',
      icon: 'pi-building',
      iconColor: 'text-blue-600',
      currencies: this.altinkaynakCurrencies(),
      colSpan: 1,
    },
  ]);

  readonly tenantChartCard = computed<ChartCardConfig | null>(() => {
    const stats = this.stats();
    if (!stats) return null;

    return {
      title: 'Aylık Kiracı Kayıtları',
      subtitle: 'Son 12 ay',
      data: stats.monthlyTenantRegistrations.map((m) => ({ label: m.month, value: m.count })),
      color: 'emerald',
    };
  });

  readonly userChartCard = computed<ChartCardConfig | null>(() => {
    const stats = this.stats();
    if (!stats) return null;

    return {
      title: 'Aylık Kullanıcı Kayıtları',
      subtitle: 'Son 12 ay',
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
          label: 'Sağlıklı',
          severity: 'success',
          icon: 'pi pi-check-circle',
        };
      case 'Degraded':
        return {
          label: 'Sınırlı',
          severity: 'warn',
          icon: 'pi pi-exclamation-triangle',
        };
      case 'Unhealthy':
        return {
          label: 'Sağlıksız',
          severity: 'danger',
          icon: 'pi pi-times-circle',
        };
      default:
        // Exhaustiveness check - TypeScript will error if new status added
        status satisfies never;
        return {
          label: 'Bilinmiyor',
          severity: 'warn',
          icon: 'pi pi-question-circle',
        };
    }
  }
}
