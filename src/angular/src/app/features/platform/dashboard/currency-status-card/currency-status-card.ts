import { CommonModule, DatePipe } from '@angular/common';
import { AppCurrencyPipe } from '@shared/pipes/app-currency.pipe';
import { Component, computed, input } from '@angular/core';
import { ExchangeRate, ProviderStatus } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { TagModule } from 'primeng/tag';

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
  imports: [AppCurrencyPipe, CommonModule, TagModule, DatePipe],
  templateUrl: './currency-status-card.html',
})
export class CurrencyStatusCard {
  data = input.required<CurrencyCardData>();
  protected readonly t = injectT();

  /**
   * Status info based on ProviderStatus and rejection reason
   */
  readonly statusInfo = computed<{ label: string; severity: 'success' | 'warn' | 'danger' }>(() => {
    const status = this.data().status;
    const isActive = this.data().isActive;
    const rejectionReason = this.data().rejectionReason;

    if (status === 'Valid') {
      if (rejectionReason) {
        return { label: this.t('dashboard.statusWarning'), severity: 'warn' };
      } else {
        return {
          label: isActive ? this.t('dashboard.statusValid') : this.t('dashboard.statusBackup'),
          severity: 'success',
        };
      }
    }

    let label: string;
    switch (status) {
      case 'Stale':
        label = this.t('dashboard.statusStale');
        break;
      case 'Anomalous':
        label = this.t('dashboard.statusAnomalous');
        break;
      case 'Missing':
        label = this.t('dashboard.statusMissing');
        break;
      default:
        label = this.t('dashboard.statusWaiting');
    }
    return { label, severity: 'danger' };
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
