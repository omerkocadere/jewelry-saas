import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { ChartModule } from 'primeng/chart';
import { CardModule } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { SkeletonModule } from 'primeng/skeleton';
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
    const textColor = documentStyle.getPropertyValue('--p-text-color');
    const textColorSecondary = documentStyle.getPropertyValue('--p-text-muted-color');
    const surfaceBorder = documentStyle.getPropertyValue('--p-content-border-color');

    this.chartOptions.set({
      maintainAspectRatio: false,
      aspectRatio: 0.6,
      plugins: {
        legend: {
          labels: {
            color: textColor,
          },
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

    // Tenant registrations chart
    this.tenantChartData.set({
      labels: data.monthlyTenantRegistrations.map((m) => m.month),
      datasets: [
        {
          label: 'Yeni Kiracılar',
          data: data.monthlyTenantRegistrations.map((m) => m.count),
          fill: true,
          borderColor: documentStyle.getPropertyValue('--p-primary-500'),
          backgroundColor: documentStyle.getPropertyValue('--p-primary-100'),
          tension: 0.4,
        },
      ],
    });

    // User registrations chart
    this.userChartData.set({
      labels: data.monthlyUserRegistrations.map((m) => m.month),
      datasets: [
        {
          label: 'Yeni Kullanıcılar',
          data: data.monthlyUserRegistrations.map((m) => m.count),
          fill: true,
          borderColor: documentStyle.getPropertyValue('--p-green-500'),
          backgroundColor: documentStyle.getPropertyValue('--p-green-100'),
          tension: 0.4,
        },
      ],
    });
  }

  /**
   * Get success severity for active tenant status tag
   */
  getSuccessSeverity(): 'success' {
    return 'success';
  }

  /**
   * Get danger severity for inactive tenant status tag
   */
  getDangerSeverity(): 'danger' {
    return 'danger';
  }

  /**
   * Calculate growth percentage
   */
  calculateGrowth(last7Days: number, last30Days: number): number {
    if (last30Days === 0) return 0;
    // Compare last 7 days to previous 7 days (approximation)
    const previous7Days = last30Days - last7Days;
    if (previous7Days === 0) return last7Days > 0 ? 100 : 0;
    return Math.round(((last7Days - previous7Days) / previous7Days) * 100);
  }

  /**
   * Reload dashboard data
   */
  refresh(): void {
    this.loadDashboardData();
  }
}
