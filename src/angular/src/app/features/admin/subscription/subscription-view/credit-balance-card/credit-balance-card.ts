import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject } from '@angular/core';
import { injectT } from '@core/i18n';
import { Skeleton } from 'primeng/skeleton';
import { CreditWalletStore } from '../credit-wallet/credit-wallet.store';

/**
 * Compact AI Studio credit balance summary, shown inside the subscription Overview tab.
 * Reads from the shared {@link CreditWalletStore}; purchases made in the AI+ tab refresh it live.
 */
@Component({
  selector: 'app-credit-balance-card',
  templateUrl: './credit-balance-card.html',
  imports: [DatePipe, DecimalPipe, Skeleton],
})
export class CreditBalanceCard {
  protected readonly store = inject(CreditWalletStore);
  protected readonly t = injectT();

  /** Returns CSS colour class: orange if the lot expires within 30 days, muted otherwise. */
  protected lotClass(expiresAt: string): string {
    const daysLeft = (new Date(expiresAt).getTime() - Date.now()) / (1000 * 60 * 60 * 24);
    return daysLeft <= 30 ? 'text-accent-warn' : 'text-muted-color';
  }
}
