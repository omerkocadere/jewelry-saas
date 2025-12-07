import { Component, input, computed } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { TagModule } from 'primeng/tag';
import { Message } from 'primeng/message';
import { ExchangeRate, ProviderStatus } from '@core/api/api-client';

export interface CurrencyStatusDisplay {
  label: string;
  severity: 'success' | 'warn' | 'danger';
  icon: string;
}

export interface CurrencyCardData {
  name: string;
  code: string;
  iconColor: 'amber' | 'emerald';
  rate: ExchangeRate | undefined;
  status: ProviderStatus;
  isActive: boolean;
  rejectionReason: string | undefined;
}

/**
 * Reusable currency status card component
 * Displays exchange rate status with buying/selling prices and last update time
 */
@Component({
  selector: 'app-currency-status-card',
  standalone: true,
  imports: [CommonModule, TagModule, DatePipe, Message],
  templateUrl: './currency-status-card.html',
})
export class CurrencyStatusCard {
  data = input.required<CurrencyCardData>();

  /**
   * Computed status display based on ProviderStatus
   */
  readonly statusDisplay = computed(() => {
    const status = this.data().status;
    const isActive = this.data().isActive;

    switch (status) {
      case 'Valid':
        return {
          label: isActive ? 'Aktif' : 'Geçerli',
          severity: 'success' as const,
          icon: 'pi pi-check-circle',
        };
      case 'Stale':
        return {
          label: 'Eski Veri',
          severity: 'warn' as const,
          icon: 'pi pi-exclamation-triangle',
        };
      case 'Anomalous':
        return {
          label: 'Anomali',
          severity: 'danger' as const,
          icon: 'pi pi-exclamation-circle',
        };
      case 'Missing':
        return { label: 'Veri Yok', severity: 'danger' as const, icon: 'pi pi-times-circle' };
      default:
        return { label: 'Bekleniyor', severity: 'warn' as const, icon: 'pi pi-clock' };
    }
  });

  /**
   * Computed system status message (rejection reason only)
   */
  readonly systemStatusMessage = computed(() => {
    const rejectionReason = this.data().rejectionReason;

    if (rejectionReason) {
      return {
        severity: 'error' as const,
        text: '⚠️ İŞLEM YAPILAMAZ: ' + rejectionReason,
      };
    }

    return null;
  });

  /**
   * Returns icon color classes
   */
  getIconColorClass(): string {
    return this.data().iconColor === 'amber' ? 'text-amber-500' : 'text-emerald-500';
  }
}
