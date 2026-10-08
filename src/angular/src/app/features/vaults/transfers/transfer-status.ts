import type { VaultTransferStatus } from '@core/api/models';

/**
 * The colour a transfer's status wears, in one place.
 *
 * <p>Two screens show it — the list and the detail — and a jeweler taps from one straight into the
 * other. A second copy is how the same transfer comes to read "beklemede" in orange on one screen and
 * grey on the next.</p>
 *
 * <p><b>Refused and cancelled are red, as on the product transfers screen.</b> The two lists sit side by
 * side in the menu and share their words — Reddedildi, İptal Edildi — so a word must not wear a
 * different colour on each. (Both once read grey here, on the argument that refusing a handover is an
 * ordinary thing to do; the other screen's red was the older and the wider habit.)</p>
 */
export function transferSeverity(status: VaultTransferStatus): 'warn' | 'success' | 'danger' {
  switch (status) {
    case 'Pending':
      return 'warn';
    case 'Approved':
      return 'success';
    default:
      return 'danger';
  }
}
