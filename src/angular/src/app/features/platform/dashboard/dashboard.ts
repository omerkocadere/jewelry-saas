import { CommonModule, DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Client, DashboardStatisticsDto, HealthDto, HealthStatus } from '@core/api/api-client';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { Subject, interval, merge, of } from 'rxjs';
import { PageHeaderComponent } from '@shared/ui';
import { catchError, startWith, switchMap } from 'rxjs/operators';
import { ChartCard, ChartCardConfig } from './chart-card/chart-card';
import { CurrencyCardData } from './currency-status-card/currency-status-card';
import {
  ProviderCurrencyCardComponent,
  ProviderCurrencyData,
} from './provider-currency-card/provider-currency-card';
import { SummaryCard, SummaryCardData } from './summary-card/summary-card';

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
 * Displays key statistics for the entire platform:
 * - Summary cards (totals & growth)
 * - Line charts for monthly registrations
 * - Recent tenants table
 *
 * Uses NSwag-generated Client and DashboardStatisticsDto for type safety.
 */
@Component({
  selector: 'app-dashboard',
  standalone: true,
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
export class Dashboard implements OnInit {
  private readonly apiClient = inject(Client);
  private readonly destroyRef = inject(DestroyRef);

  // Configuration
  private readonly HEALTH_CHECK_INTERVAL_MS = 30000; // 30 seconds

  // Trigger for manual health refresh
  private readonly refreshHealth$ = new Subject<void>();

  // State
  readonly statsLoading = signal(true);
  readonly healthLoading = signal(true);
  readonly error = signal<string | null>(null);
  readonly stats = signal<DashboardStatisticsDto | null>(null);
  readonly health = signal<HealthDto | null>(null);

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
        iconColor: 'sky',
      },
      {
        title: 'Toplam Mağaza',
        value: stats.totalStores,
        subtitle: 'Tüm kiracılar',
        icon: 'pi-shop',
        iconColor: 'amber',
      },
      {
        title: 'Toplam Ürün',
        value: stats.totalProducts,
        subtitle: 'Tüm mağazalar',
        icon: 'pi-box',
        iconColor: 'violet',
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
        rate: health.gold.haremRate,
        status: health.gold.haremStatus,
        isActive: health.gold.preferredProvider === 'Harem',
        rejectionReason: health.gold.rejectionReason,
      },
      {
        name: 'Dolar',
        code: 'USD/TRY',
        rate: health.usd?.haremRate,
        status: health.usd?.haremStatus ?? 'Missing',
        isActive: health.usd?.preferredProvider === 'Harem',
        rejectionReason: health.usd?.rejectionReason,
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
        rate: health.gold.altinkaynakRate,
        status: health.gold.altinkaynakStatus,
        isActive: health.gold.preferredProvider === 'Altinkaynak',
        rejectionReason: health.gold.rejectionReason,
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
      data: stats.monthlyTenantRegistrations,
      color: 'emerald',
    };
  });

  readonly userChartCard = computed<ChartCardConfig | null>(() => {
    const stats = this.stats();
    if (!stats) return null;

    return {
      title: 'Aylık Kullanıcı Kayıtları',
      subtitle: 'Son 12 ay',
      data: stats.monthlyUserRegistrations,
      color: 'sky',
    };
  });

  ngOnInit(): void {
    this.loadDashboardData();
    // Start health monitoring asynchronously to avoid blocking stats API
    setTimeout(() => this.startHealthMonitoring(), 0);
  }

  private loadDashboardData(): void {
    this.statsLoading.set(true);
    this.error.set(null);

    this.apiClient.getDashboardStatistics().subscribe({
      next: (data) => {
        this.stats.set(data);
        this.statsLoading.set(false);
      },
      error: (err) => {
        console.error('Dashboard load failed:', err);
        this.error.set('Dashboard verileri yüklenirken bir hata oluştu.');
        this.statsLoading.set(false);
      },
    });
  }

  /**
   * Reload dashboard data and health information
   */
  refresh(): void {
    this.loadDashboardData();
    this.healthLoading.set(true); // Set health loading to true
    this.refreshHealth$.next(); // Trigger health monitoring immediately
  }

  /**
   * Start health monitoring with configurable polling interval
   * Supports manual refresh via refreshHealth$ Subject to avoid code duplication
   */
  private startHealthMonitoring(): void {
    // Merge automatic interval polling with manual refresh trigger
    merge(interval(this.HEALTH_CHECK_INTERVAL_MS).pipe(startWith(0)), this.refreshHealth$)
      .pipe(
        switchMap(() => {
          this.healthLoading.set(true);
          return this.apiClient.getHealth().pipe(
            catchError((err) => {
              // 503 status: backend may return health data with "Degraded" status
              // Verify err.result exists and is valid HealthDto before using
              if (err.status === 503 && err.result && typeof err.result === 'object') {
                return of(err.result);
              }
              // For other errors or missing result, return null (health widget shows skeleton)
              return of(null);
            })
          );
        }),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: (health) => {
          if (health) {
            this.health.set(health);
            this.healthLoading.set(false);
          }
        },
      });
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
