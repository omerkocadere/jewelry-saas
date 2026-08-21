import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { injectT } from '@core/i18n';
import { Skeleton } from 'primeng/skeleton';
import { isLotExpiringSoon, nextExpiringLot } from '../../subscription.utils';
import { CreditWalletStore } from '../credit-wallet/credit-wallet.store';

/**
 * Compact AI Studio credit balance summary, shown inside the subscription Overview tab.
 * Reads from the shared {@link CreditWalletStore}; purchases made in the AI+ tab refresh it live.
 *
 * A summary and not a breakdown: it quotes the total and the lot that expires first, because those
 * are the two facts worth a glance. Listing every lot made this card grow with the wallet.
 */
@Component({
  selector: 'app-credit-balance-card',
  templateUrl: './credit-balance-card.html',
  imports: [DatePipe, DecimalPipe, Skeleton],
})
export class CreditBalanceCard {
  protected readonly store = inject(CreditWalletStore);
  protected readonly t = injectT();

  /**
   * The batch about to expire — null unless one actually is, per {@link isLotExpiringSoon}.
   *
   * An unlabelled second number under the total read as a contradiction: "552,5" and then "12,5" with
   * no word saying how they relate, which invited "is that my last purchase?". A summary earns a
   * second line only when it has something to say, so this one is silent until a batch is close
   * enough that the reader could still spend it. The full breakdown is always in the AI+ tab.
   */
  protected readonly expiringSoon = computed(() => {
    const lot = nextExpiringLot(this.store.balance()?.lots ?? []);
    return lot && isLotExpiringSoon(lot.expiresAt) ? lot : null;
  });
}
