import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { ChartModule } from 'primeng/chart';
import { CardModule } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { SkeletonModule } from 'primeng/skeleton';
import { ButtonModule } from 'primeng/button';
import { Client, DashboardStatisticsDto } from '@core/api/api-client';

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

  // State
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly stats = signal<DashboardStatisticsDto | null>(null);

  // Chart configurations
  readonly tenantChartData = signal<any>(null);
  readonly userChartData = signal<any>(null);
  readonly chartOptions = signal<any>(null);

  ngOnInit(): void {
    this.loadDashboardData();
    this.initChartOptions();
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

    // Kiracı chart - emerald-600 (kartlarla aynı)
    this.tenantChartData.set({
      labels: data.monthlyTenantRegistrations.map((m) => m.month),
      datasets: [
        {
          data: data.monthlyTenantRegistrations.map((m) => m.count),
          fill: true,
          borderColor: `oklch(from ${emerald600} l c h)`,
          backgroundColor: `oklch(from ${emerald600} l c h / 0.1)`,
          tension: 0.4,
        },
      ],
    });

    // Kullanıcı chart - sky-600 (kartlarla aynı)
    this.userChartData.set({
      labels: data.monthlyUserRegistrations.map((m) => m.month),
      datasets: [
        {
          data: data.monthlyUserRegistrations.map((m) => m.count),
          fill: true,
          borderColor: `oklch(from ${sky600} l c h)`,
          backgroundColor: `oklch(from ${sky600} l c h / 0.1)`,
          tension: 0.4,
        },
      ],
    });
  }

  /**
   * Reload dashboard data
   */
  refresh(): void {
    this.loadDashboardData();
  }
}
