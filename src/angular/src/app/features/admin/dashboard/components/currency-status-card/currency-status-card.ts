import { Component, input, computed } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { TagModule } from 'primeng/tag';
import { MessageModule } from 'primeng/message';
import { ExchangeRate, ProviderStatus } from '@core/api/api-client';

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
  imports: [CommonModule, TagModule, DatePipe, MessageModule],
  templateUrl: './currency-status-card.html',
})
export class CurrencyStatusCard {
  data = input.required<CurrencyCardData>();

  /**
   * Status label based on ProviderStatus
   */
  readonly statusLabel = computed(() => {
    const status = this.data().status;
    const isActive = this.data().isActive;

    switch (status) {
      case 'Valid':
        return isActive ? 'Aktif' : 'Geçerli';
      case 'Stale':
        return 'Eski Veri';
      case 'Anomalous':
        return 'Anomali';
      case 'Missing':
        return 'Veri Yok';
      default:
        return 'Bekleniyor';
    }
  });

  /**
   * Computed card colors based on rejection status
   */
  readonly colors = computed(() => {
    const hasError = !!this.data().rejectionReason;
    return {
      card: hasError ? 'bg-red-50 border-red-300' : 'bg-green-50 border-green-300',
      icon: hasError ? 'text-red-500' : 'text-green-500',
    };
  });
}
