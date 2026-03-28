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
  /** Deviation % of this provider's rate from the anomaly baseline. Shown in card. */
  deviationPercent?: number | null;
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
   * Computed card colors based on provider status, with rejection reason as secondary signal.
   * Status takes priority: a Missing/Anomalous provider always shows red even when the
   * overall currency is still operational via fallback (rejectionReason would be undefined).
   */
  readonly colors = computed(() => {
    const status = this.data().status;
    const rejectionReason = this.data().rejectionReason;

    if (status !== 'Valid') {
      return { card: 'bg-red-50 border-red-300', icon: 'text-red-500' };
    }

    if (rejectionReason) {
      return { card: 'bg-yellow-50 border-yellow-300', icon: 'text-yellow-500' };
    }

    return { card: 'bg-green-50 border-green-300', icon: 'text-green-500' };
  });
}
