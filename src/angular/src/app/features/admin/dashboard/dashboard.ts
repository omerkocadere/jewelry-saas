import { Component, OnInit, inject, signal, DestroyRef } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule, DatePipe } from '@angular/common';
import { ChartModule } from 'primeng/chart';
import { CardModule } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { SkeletonModule } from 'primeng/skeleton';
import { ButtonModule } from 'primeng/button';
import { Client, DashboardStatisticsDto, HealthDto } from '@core/api/api-client';
import { interval, of } from 'rxjs';
import { startWith, switchMap, catchError } from 'rxjs/operators';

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
    ChartModule,
    CardModule,
    TableModule,
    TagModule,
    SkeletonModule,
    ButtonModule,
    DatePipe,
  ],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.css',
})
export class Dashboard implements OnInit {
  private readonly apiClient = inject(Client);
  private readonly destroyRef = inject(DestroyRef);

  // State
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly stats = signal<DashboardStatisticsDto | null>(null);
  readonly health = signal<HealthDto | null>(null);

  // Chart configurations
  readonly tenantChartData = signal<any>(null);
  readonly userChartData = signal<any>(null);
  readonly chartOptions = signal<any>(null);

  ngOnInit(): void {
    this.loadDashboardData();
    this.initChartOptions();
    this.startHealthMonitoring();
  }

  private loadDashboardData(): void {
    this.loading.set(true);
    this.error.set(null);

    this.apiClient.getDashboardStatistics().subscribe({
      next: (data) => {
        this.stats.set(data);
        this.buildCharts(data);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Dashboard load failed:', err);
        this.error.set('Dashboard verileri yüklenirken bir hata oluştu.');
        this.loading.set(false);
      },
    });
  }

  private initChartOptions(): void {
    const documentStyle = getComputedStyle(document.documentElement);
    const textColorSecondary = documentStyle.getPropertyValue('--p-text-muted-color');
    const surfaceBorder = documentStyle.getPropertyValue('--p-content-border-color');

    this.chartOptions.set({
      maintainAspectRatio: false,
      plugins: {
        legend: {
          display: false,
        },
      },
      scales: {
        x: {
          ticks: {
            color: textColorSecondary,
          },
          grid: {
            color: surfaceBorder,
          },
        },
        y: {
          ticks: {
            color: textColorSecondary,
            stepSize: 1,
          },
          grid: {
            color: surfaceBorder,
          },
          beginAtZero: true,
        },
      },
    });
  }

  private buildCharts(data: DashboardStatisticsDto): void {
    const documentStyle = getComputedStyle(document.documentElement);
    // Tailwind v4 CSS variables
    const emerald600 = documentStyle.getPropertyValue('--color-emerald-600');
    const sky600 = documentStyle.getPropertyValue('--color-sky-600');

    // Tenant chart - emerald-600 (same as cards)
    this.tenantChartData.set(
      this.buildChartData(
        data.monthlyTenantRegistrations,
        `oklch(from ${emerald600} l c h)`,
        `oklch(from ${emerald600} l c h / 0.1)`
      )
    );

    // User chart - sky-600 (same as cards)
    this.userChartData.set(
      this.buildChartData(
        data.monthlyUserRegistrations,
        `oklch(from ${sky600} l c h)`,
        `oklch(from ${sky600} l c h / 0.1)`
      )
    );
  }

  /**
   * Helper to build chart data for a given dataset and color
   */
  private buildChartData(
    data: { month: string; count: number }[],
    borderColor: string,
    backgroundColor: string
  ): any {
    return {
      labels: data.map((m) => m.month),
      datasets: [
        {
          data: data.map((m) => m.count),
          fill: true,
          borderColor,
          backgroundColor,
          tension: 0.4,
        },
      ],
    };
  }

  /**
   * Reload dashboard data
   */
  refresh(): void {
    this.loadDashboardData();
  }

  /**
   * Start health monitoring with 5-second polling
   */
  private startHealthMonitoring(): void {
    interval(5000)
      .pipe(
        startWith(0),
        switchMap(() =>
          this.apiClient.getHealth().pipe(
            catchError((err) => {
              // 503 status: backend returns health data with "Degraded" status
              if (err.status === 503 && err.result) {
                return of(err.result);
              }
              return of(null);
            })
          )
        ),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: (health) => {
          if (health) {
            this.health.set(health);
          }
        },
      });
  }
}
