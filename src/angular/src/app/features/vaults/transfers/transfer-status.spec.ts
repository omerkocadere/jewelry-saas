import type { VaultTransferStatus } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { transferSeverity } from './transfer-status';

describe('transferSeverity', () => {
  it('colours a kasa transfer the way the product transfers screen colours the same word', () => {
    // Pending orange, approved green, and both ways of not going through red — the product screen's
    // own table (`STATUS_SEVERITY` in `features/transfers/transfer-list`).
    const colours: Record<VaultTransferStatus, string> = {
      Pending: 'warn',
      Approved: 'success',
      Rejected: 'danger',
      Cancelled: 'danger',
    };

    for (const [status, colour] of Object.entries(colours)) {
      expect(transferSeverity(status as VaultTransferStatus), status).toBe(colour);
    }
  });
});
