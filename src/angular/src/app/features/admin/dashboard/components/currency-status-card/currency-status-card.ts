import { Component, input, computed } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { TagModule } from 'primeng/tag';
import { ExchangeRate, ProviderStatus } from '@core/api/api-client';
import { PrimeNGTagSeverity } from '@core/types/primeng.types';

export interface CurrencyCardData {
  name: string;
  code: string;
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
  imports: [CommonModule, TagModule, DatePipe],
  templateUrl: './currency-status-card.html',
})
export class CurrencyStatusCard {
  data = input.required<CurrencyCardData>();

  /**
   * Status info based on ProviderStatus and rejection reason
   */
  readonly statusInfo = computed(() => {
    const status = this.data().status;
    const isActive = this.data().isActive;
    const rejectionReason = this.data().rejectionReason;

    if (status === 'Valid') {
      if (rejectionReason) {
        return { label: 'Uyarı', severity: 'warn' as PrimeNGTagSeverity };
      } else {
        return { label: isActive ? 'Aktif' : 'Yedek', severity: 'success' as PrimeNGTagSeverity };
      }
    }

    let label: string;
    switch (status) {
      case 'Stale':
        label = 'Eski Veri';
        break;
      case 'Anomalous':
        label = 'Anomali';
        break;
      case 'Missing':
        label = 'Veri Yok';
        break;
      default:
        label = 'Bekleniyor';
    }
    return { label, severity: 'danger' as PrimeNGTagSeverity };
  });

  /**
   * Computed card colors based on rejection status
   */
  readonly colors = computed(() => {
    const status = this.data().status;
    const rejectionReason = this.data().rejectionReason;

    if (status === 'Valid' && rejectionReason) {
      return {
        card: 'bg-yellow-50 border-yellow-300',
        icon: 'text-yellow-500',
      };
    }

    return {
      card: rejectionReason ? 'bg-red-50 border-red-300' : 'bg-green-50 border-green-300',
      icon: rejectionReason ? 'text-red-500' : 'text-green-500',
    };
  });
}
