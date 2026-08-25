import type { VaultTransferStatus } from '@core/api/models';

/**
 * The colour a transfer's status wears, in one place.
 *
 * <p>Two screens show it — the list and the detail — and a jeweler taps from one straight into the
 * other. A second copy is how the same transfer comes to read "bekliyor" in orange on one screen and
 * grey on the next.</p>
 *
 * <p><b>Rejected and cancelled are not errors.</b> Refusing a handover is an ordinary thing to do at a
 * counter, and painting it red teaches people that the screen is angry with them.</p>
 */
export function transferSeverity(status: VaultTransferStatus): 'warn' | 'success' | 'secondary' {
  switch (status) {
    case 'Pending':
      return 'warn';
    case 'Approved':
      return 'success';
    default:
      return 'secondary';
  }
}
