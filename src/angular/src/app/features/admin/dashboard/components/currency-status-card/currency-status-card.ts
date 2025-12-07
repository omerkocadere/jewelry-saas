import { Component, input, computed } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { TagModule } from 'primeng/tag';
import { Message } from 'primeng/message';
import { CurrencyStatusDto } from '@core/api/api-client';

export interface CurrencyStatusDisplay {
  label: string;
  severity: 'success' | 'warn' | 'danger';
  icon: string;
}

export interface CurrencyCardData {
  name: string;
  code: string;
  iconColor: 'amber' | 'emerald';
  status: CurrencyStatusDto;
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
   * Computed status display based on currency data
   */
  readonly statusDisplay = computed(() => {
    const status = this.data().status;
    if (!status) {
      return { label: 'Bekleniyor', severity: 'warn' as const, icon: 'pi pi-clock' };
    }
    if (!status.hasData) {
      return { label: 'Veri Yok', severity: 'danger' as const, icon: 'pi pi-times-circle' };
    }
    if (status.isStale) {
      return {
        label: 'Eski Veri',
        severity: 'warn' as const,
        icon: 'pi pi-exclamation-triangle',
      };
    }
    return { label: 'Aktif', severity: 'success' as const, icon: 'pi pi-check-circle' };
  });

  /**
   * Returns icon color classes
   */
  getIconColorClass(): string {
    return this.data().iconColor === 'amber' ? 'text-amber-500' : 'text-emerald-500';
  }
}
